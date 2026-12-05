using System.Diagnostics;
using shitbotteam.ultra.desktop.Models;

namespace shitbotteam.ultra.desktop.Services;

public enum CoreStartDisposition { StartedByDesktop, AttachedToExisting }

public sealed record CoreStartResult(
    CoreStartDisposition Disposition, Uri Endpoint, CoreInstanceInfo? Instance);

public sealed class CoreProcessManager : IDisposable
{
    private readonly CoreApiClient _apiClient;
    private readonly SemaphoreSlim _lifecycleLock = new(1, 1);
    private Process? _managedProcess;
    private Uri? _managedEndpoint;
    private bool _disposed;

    public CoreProcessManager(CoreApiClient apiClient) => _apiClient = apiClient;
    public event Action<int>? ManagedProcessExited;
    public bool IsManagedProcessRunning => IsRunning(_managedProcess);
    public bool IsManagedProcessFor(Uri? endpoint) => endpoint is not null &&
        Equals(_managedEndpoint, endpoint) && IsManagedProcessRunning;

    public async Task<CoreStartResult> StartOrAttachAsync(
        string executablePath, string arguments, Uri endpoint, CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var directory = CorePaths.GetDefaultConfigDirectory();
            if (IsRunning(_managedProcess))
            {
                var current = await CoreInstanceDiscovery.TryReadAsync(directory, _managedProcess!.Id, cancellationToken);
                if (current is null)
                    throw new InvalidOperationException("The managed Core is running but has not published valid instance information. Stop or wait for that process before starting another.");
                _managedEndpoint = current.Endpoint;
                return new(CoreStartDisposition.StartedByDesktop, current.Endpoint, current);
            }
            ReleaseExitedProcess();
            // A local configuration directory identifies the instance even after
            // its configured listen port changes. Never infer identity from 401.
            if (endpoint.IsLoopback)
            {
                var current = await CoreInstanceDiscovery.TryReadAsync(directory, cancellationToken: cancellationToken);
                if (current is not null && await _apiClient.ProbeAsync(current.Endpoint, cancellationToken))
                    return new(CoreStartDisposition.AttachedToExisting, current.Endpoint, current);
            }
            if (await _apiClient.ProbeAsync(endpoint, cancellationToken))
                return new(CoreStartDisposition.AttachedToExisting, endpoint, null);
            if (!endpoint.IsLoopback || endpoint.Scheme != Uri.UriSchemeHttp)
                throw new InvalidOperationException("Desktop starts local HTTP Core hosts only. Use advanced connection settings for an external Core.");
            if (string.IsNullOrWhiteSpace(executablePath))
                throw new ArgumentException("A Core host executable path is required.", nameof(executablePath));
            arguments ??= string.Empty;
            if (arguments.Length > 2048 || arguments.Contains('\0'))
                throw new ArgumentException("Core host arguments must be 2048 characters or fewer and cannot contain NUL.", nameof(arguments));
            var fullPath = Path.GetFullPath(executablePath);
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("The bundled Core executable was not found. Set a compatible host path in advanced connection settings.");
            var start = new ProcessStartInfo
            {
                FileName = fullPath, Arguments = arguments,
                WorkingDirectory = Path.GetDirectoryName(fullPath)!,
                UseShellExecute = false, CreateNoWindow = false
            };
            start.Environment["SHITBOTULTRA_CONFIG_DIR"] = directory;
            var process = Process.Start(start) ?? throw new InvalidOperationException("Windows did not create the Core host process.");
            _managedProcess = process;
            _managedEndpoint = null;
            process.EnableRaisingEvents = true;
            process.Exited += OnManagedProcessExited;
            WindowsConsoleControl.TryHideConsole((uint)process.Id);
            try
            {
                var deadline = Stopwatch.StartNew();
                while (deadline.Elapsed < TimeSpan.FromSeconds(45))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (process.HasExited)
                        throw new InvalidOperationException($"The Core host exited before Core became ready (exit code {process.ExitCode}).");
                    var current = await CoreInstanceDiscovery.TryReadAsync(directory, process.Id, cancellationToken);
                    if (current is not null && await _apiClient.ProbeAsync(current.Endpoint, cancellationToken))
                    {
                        _managedEndpoint = current.Endpoint;
                        return new(CoreStartDisposition.StartedByDesktop, current.Endpoint, current);
                    }
                    await Task.Delay(250, cancellationToken);
                }
                throw new TimeoutException("Core did not publish its ready instance within 45 seconds.");
            }
            catch
            {
                // This process was created by this incomplete startup attempt.
                // Cancelled startup must not leave an untracked host behind.
                await CleanupFailedStartupAsync(process);
                throw;
            }
        }
        finally { _lifecycleLock.Release(); }
    }

    public async Task<bool> StopManagedAsync(TimeSpan? timeout = null, CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            if (!IsRunning(_managedProcess)) { ReleaseExitedProcess(); return true; }
            var process = _managedProcess!;
            if (!WindowsConsoleControl.TrySendInterrupt((uint)process.Id)) return false;
            try { await process.WaitForExitAsync(cancellationToken).WaitAsync(timeout ?? TimeSpan.FromSeconds(15), cancellationToken); }
            catch (TimeoutException) { return false; }
            ReleaseExitedProcess();
            return true;
        }
        finally { _lifecycleLock.Release(); }
    }

    public async Task ForceStopManagedAsync(CancellationToken cancellationToken = default)
    {
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            if (!IsRunning(_managedProcess)) { ReleaseExitedProcess(); return; }
            var process = _managedProcess!;
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(cancellationToken);
            ReleaseExitedProcess();
        }
        finally { _lifecycleLock.Release(); }
    }

    private async Task CleanupFailedStartupAsync(Process process)
    {
        try
        {
            if (IsRunning(process) && WindowsConsoleControl.TrySendInterrupt((uint)process.Id))
            {
                try { await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(8)); }
                catch (TimeoutException) { }
            }
            if (IsRunning(process))
            {
                process.Kill(entireProcessTree: true);
                await process.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(5));
            }
        }
        finally
        {
            // Keep ownership if Windows refused termination, so the UI can
            // still stop this exact process instead of forgetting its handle.
            ReleaseExitedProcess();
        }
    }

    private static bool IsRunning(Process? process)
    {
        try { return process is not null && !process.HasExited; }
        catch (InvalidOperationException) { return false; }
    }

    private void OnManagedProcessExited(object? sender, EventArgs args)
    {
        var exitCode = -1;
        try { if (sender is Process process) exitCode = process.ExitCode; }
        catch (InvalidOperationException) { }
        ManagedProcessExited?.Invoke(exitCode);
    }

    private void ReleaseExitedProcess()
    {
        if (_managedProcess is not { } process || IsRunning(process)) return;
        process.Exited -= OnManagedProcessExited;
        process.Dispose();
        _managedProcess = null;
        _managedEndpoint = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_managedProcess is { } process)
        {
            process.Exited -= OnManagedProcessExited;
            process.Dispose();
            _managedProcess = null;
            _managedEndpoint = null;
        }
        _lifecycleLock.Dispose();
    }
}
