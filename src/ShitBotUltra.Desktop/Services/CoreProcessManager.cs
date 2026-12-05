using System.Diagnostics;
using Microsoft.Win32.SafeHandles;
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
    private SafeFileHandle? _managedJob;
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
            var workingDirectory = Path.GetDirectoryName(fullPath)!;
            var process = WindowsConsoleControl.StartHiddenConsoleProcess(
                fullPath,
                arguments,
                workingDirectory,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["SHITBOTULTRA_CONFIG_DIR"] = directory
                });
            _managedProcess = process;
            _managedEndpoint = null;
            _managedJob?.Dispose();
            _managedJob = WindowsConsoleControl.TryCreateKillOnCloseJob(process);
            process.EnableRaisingEvents = true;
            process.Exited += OnManagedProcessExited;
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
            if (!await TryGracefulStopProcessAsync(process, timeout ?? TimeSpan.FromSeconds(15), cancellationToken))
                return false;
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
            await ForceKillProcessTreeAsync(process, cancellationToken);
            ReleaseExitedProcess();
        }
        finally { _lifecycleLock.Release(); }
    }

    /// <summary>
    /// Stops the Desktop-managed Core process for application exit: attempts a
    /// graceful Ctrl+C shutdown first, then terminates the process tree on timeout.
    /// </summary>
    public async Task ShutdownManagedAsync(TimeSpan? gracefulTimeout = null, CancellationToken cancellationToken = default)
    {
        if (_disposed) return;
        await _lifecycleLock.WaitAsync(cancellationToken);
        try
        {
            if (_disposed || !IsRunning(_managedProcess)) { ReleaseExitedProcess(); return; }
            await TerminateManagedProcessAsync(_managedProcess!, gracefulTimeout ?? TimeSpan.FromSeconds(5), cancellationToken);
        }
        finally
        {
            ReleaseExitedProcess();
            _lifecycleLock.Release();
        }
    }

    private static async Task TerminateManagedProcessAsync(Process process, TimeSpan gracefulTimeout, CancellationToken cancellationToken)
    {
        if (!await TryGracefulStopProcessAsync(process, gracefulTimeout, cancellationToken) && IsRunning(process))
        {
            try
            {
                await ForceKillProcessTreeAsync(process, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5), CancellationToken.None);
            }
            catch (TimeoutException)
            {
                // Leave handle ownership until Windows finishes process teardown or Job Object closes.
            }
        }
    }

    private static async Task<bool> TryGracefulStopProcessAsync(Process process, TimeSpan timeout, CancellationToken cancellationToken)
    {
        if (!WindowsConsoleControl.TrySendInterrupt((uint)process.Id)) return !IsRunning(process);
        try
        {
            await process.WaitForExitAsync(cancellationToken).WaitAsync(timeout, cancellationToken);
            return true;
        }
        catch (TimeoutException)
        {
            return !IsRunning(process);
        }
    }

    private static async Task ForceKillProcessTreeAsync(Process process, CancellationToken cancellationToken)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception exception) when ((exception is InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception) && !IsRunning(process))
        {
            return;
        }
        await process.WaitForExitAsync(cancellationToken);
    }

    private async Task CleanupFailedStartupAsync(Process process)
    {
        try
        {
            if (IsRunning(process))
            {
                await TerminateManagedProcessAsync(process, TimeSpan.FromSeconds(8), CancellationToken.None);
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
        _managedJob?.Dispose();
        _managedJob = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_managedProcess is { } process)
        {
            if (IsRunning(process))
            {
                try
                {
                    if (!WindowsConsoleControl.TrySendInterrupt((uint)process.Id) || !process.WaitForExit(1500))
                    {
                        process.Kill(entireProcessTree: true);
                        process.WaitForExit(1500);
                    }
                }
                catch (Exception) { /* Best-effort synchronous teardown; closing the Job Object enforces termination. */ }
            }
            process.Exited -= OnManagedProcessExited;
            process.Dispose();
            _managedProcess = null;
            _managedEndpoint = null;
        }
        _managedJob?.Dispose();
        _managedJob = null;
        _lifecycleLock.Dispose();
    }
}
