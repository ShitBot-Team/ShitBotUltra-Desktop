using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace shitbotteam.ultra.desktop.Services;

internal static class WindowsConsoleControl
{
    private const uint CtrlCEvent = 0;
    private const int HideWindow = 0;
    private const int StartfUseShowWindow = 0x00000001;
    private const uint CreateNewConsole = 0x00000010;
    private const uint CreateUnicodeEnvironment = 0x00000400;
    private const int JobObjectExtendedLimitInformationClass = 9;
    private const uint JobObjectLimitKillOnJobClose = 0x00002000;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int cb;
        public string? lpReserved;
        public string? lpDesktop;
        public string? lpTitle;
        public int dwX;
        public int dwY;
        public int dwXSize;
        public int dwYSize;
        public int dwXCountChars;
        public int dwYCountChars;
        public int dwFillAttribute;
        public int dwFlags;
        public short wShowWindow;
        public short cbReserved2;
        public IntPtr lpReserved2;
        public IntPtr hStdInput;
        public IntPtr hStdOutput;
        public IntPtr hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInformation
    {
        public IntPtr hProcess;
        public IntPtr hThread;
        public uint dwProcessId;
        public uint dwThreadId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct IoCounters
    {
        public ulong ReadOperationCount;
        public ulong WriteOperationCount;
        public ulong OtherOperationCount;
        public ulong ReadTransferCount;
        public ulong WriteTransferCount;
        public ulong OtherTransferCount;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectBasicLimitInformation
    {
        public long PerProcessUserTimeLimit;
        public long PerJobUserTimeLimit;
        public uint LimitFlags;
        public UIntPtr MinimumWorkingSetSize;
        public UIntPtr MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public UIntPtr Affinity;
        public uint PriorityClass;
        public uint SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct JobObjectExtendedLimitInformation
    {
        public JobObjectBasicLimitInformation BasicLimitInformation;
        public IoCounters IoInfo;
        public UIntPtr ProcessMemoryLimit;
        public UIntPtr JobMemoryLimit;
        public UIntPtr PeakProcessMemoryUsed;
        public UIntPtr PeakJobMemoryUsed;
    }

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CreateProcessW(
        string? lpApplicationName,
        char[] lpCommandLine,
        IntPtr lpProcessAttributes,
        IntPtr lpThreadAttributes,
        [MarshalAs(UnmanagedType.Bool)] bool bInheritHandles,
        uint dwCreationFlags,
        IntPtr lpEnvironment,
        string? lpCurrentDirectory,
        ref StartupInfo lpStartupInfo,
        out ProcessInformation lpProcessInformation);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool CloseHandle(IntPtr handle);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetExitCodeProcess(IntPtr processHandle, out uint exitCode);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool AttachConsole(uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool FreeConsole();

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GenerateConsoleCtrlEvent(uint controlEvent, uint processGroupId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool SetConsoleCtrlHandler(IntPtr handler, bool add);

    [DllImport("kernel32.dll")]
    private static extern IntPtr GetConsoleWindow();

    [DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr windowHandle, int command);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern SafeFileHandle CreateJobObjectW(IntPtr jobAttributes, string? name);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetInformationJobObject(
        SafeFileHandle jobHandle,
        int infoClass,
        ref JobObjectExtendedLimitInformation info,
        uint infoLength);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AssignProcessToJobObject(SafeFileHandle jobHandle, IntPtr processHandle);

    /// <summary>
    /// Starts a console process with a hidden console allocated from creation so
    /// no window pops up or triggers a terminal host, while retaining Ctrl+C support.
    /// </summary>
    public static Process StartHiddenConsoleProcess(
        string executablePath,
        string arguments,
        string workingDirectory,
        IReadOnlyDictionary<string, string>? environmentOverrides = null)
    {
        var commandLine = string.IsNullOrWhiteSpace(arguments)
            ? QuoteArgument(executablePath)
            : $"{QuoteArgument(executablePath)} {arguments}";
        var commandBuffer = new char[commandLine.Length + 1];
        commandLine.CopyTo(0, commandBuffer, 0, commandLine.Length);

        var startup = new StartupInfo
        {
            cb = Marshal.SizeOf<StartupInfo>(),
            dwFlags = StartfUseShowWindow,
            wShowWindow = HideWindow
        };

        var environmentPtr = BuildUnicodeEnvironmentBlock(environmentOverrides);
        var processInfo = default(ProcessInformation);
        try
        {
            if (!CreateProcessW(
                executablePath,
                commandBuffer,
                IntPtr.Zero,
                IntPtr.Zero,
                bInheritHandles: false,
                CreateNewConsole | CreateUnicodeEnvironment,
                environmentPtr,
                workingDirectory,
                ref startup,
                out processInfo))
            {
                throw new InvalidOperationException("Windows did not create the Core host process.");
            }

            if (processInfo.hThread != IntPtr.Zero)
            {
                CloseHandle(processInfo.hThread);
                processInfo.hThread = IntPtr.Zero;
            }

            try
            {
                return Process.GetProcessById(checked((int)processInfo.dwProcessId));
            }
            catch (ArgumentException)
            {
                if (GetExitCodeProcess(processInfo.hProcess, out var exitCode))
                {
                    throw new InvalidOperationException($"The Core host exited before Core became ready (exit code {unchecked((int)exitCode)}).");
                }
                throw new InvalidOperationException("The Core host exited before Core became ready (exit code -1).");
            }
        }
        finally
        {
            if (processInfo.hThread != IntPtr.Zero) CloseHandle(processInfo.hThread);
            if (processInfo.hProcess != IntPtr.Zero) CloseHandle(processInfo.hProcess);
            if (environmentPtr != IntPtr.Zero) Marshal.FreeHGlobal(environmentPtr);
        }
    }

    public static void TryHideConsole(uint processId)
    {
        if (!AttachConsole(processId))
        {
            return;
        }

        try
        {
            var window = GetConsoleWindow();
            if (window != IntPtr.Zero)
            {
                ShowWindow(window, HideWindow);
            }
        }
        finally
        {
            FreeConsole();
        }
    }

    public static bool TrySendInterrupt(uint processId)
    {
        if (!AttachConsole(processId))
        {
            return false;
        }

        try
        {
            SetConsoleCtrlHandler(IntPtr.Zero, add: true);
            return GenerateConsoleCtrlEvent(CtrlCEvent, 0);
        }
        finally
        {
            FreeConsole();
            SetConsoleCtrlHandler(IntPtr.Zero, add: false);
        }
    }

    /// <summary>
    /// Binds a managed Core process to a Windows Job Object configured to kill
    /// the process tree automatically if Desktop terminates unexpectedly.
    /// </summary>
    public static SafeFileHandle? TryCreateKillOnCloseJob(Process process)
    {
        var job = CreateJobObjectW(IntPtr.Zero, null);
        if (job.IsInvalid)
        {
            job.Dispose();
            return null;
        }

        var info = new JobObjectExtendedLimitInformation
        {
            BasicLimitInformation = new JobObjectBasicLimitInformation
            {
                LimitFlags = JobObjectLimitKillOnJobClose
            }
        };

        try
        {
            if (!SetInformationJobObject(
                    job,
                    JobObjectExtendedLimitInformationClass,
                    ref info,
                    checked((uint)Marshal.SizeOf<JobObjectExtendedLimitInformation>()))
                || !AssignProcessToJobObject(job, process.Handle))
            {
                job.Dispose();
                return null;
            }
            return job;
        }
        catch (Exception exception) when (exception is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            job.Dispose();
            return null;
        }
    }

    private static IntPtr BuildUnicodeEnvironmentBlock(IReadOnlyDictionary<string, string>? overrides)
    {
        var entries = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (System.Collections.DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && entry.Value is string value
                && !string.IsNullOrEmpty(key) && !key.Contains('=') && !key.Contains('\0') && !value.Contains('\0'))
            {
                entries[key] = value;
            }
        }
        if (overrides is not null)
        {
            foreach (var (key, value) in overrides)
            {
                if (!string.IsNullOrEmpty(key) && !key.Contains('=') && !key.Contains('\0') && !value.Contains('\0'))
                {
                    entries[key] = value;
                }
            }
        }
        var builder = new StringBuilder();
        foreach (var (key, value) in entries)
        {
            builder.Append(key).Append('=').Append(value).Append('\0');
        }
        if (builder.Length == 0) builder.Append('\0');
        builder.Append('\0');
        return Marshal.StringToHGlobalUni(builder.ToString());
    }

    private static string QuoteArgument(string argument)
    {
        if (argument.Length > 0 && !argument.Any(c => char.IsWhiteSpace(c) || c == '"'))
        {
            return argument;
        }
        var builder = new StringBuilder("\"");
        var backslashes = 0;
        foreach (var ch in argument)
        {
            if (ch == '\\') { backslashes++; continue; }
            if (ch == '"')
            {
                builder.Append('\\', backslashes * 2 + 1).Append('"');
                backslashes = 0;
                continue;
            }
            if (backslashes > 0) { builder.Append('\\', backslashes); backslashes = 0; }
            builder.Append(ch);
        }
        if (backslashes > 0) builder.Append('\\', backslashes * 2);
        builder.Append('"');
        return builder.ToString();
    }
}
