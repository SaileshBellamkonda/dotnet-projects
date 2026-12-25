using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>Optional settings for a child process.</summary>
internal sealed class ChildOptions
{
    public string? Desktop { get; init; }

    public uint Flags { get; init; } = ChildProcess.NoWindow;

    /// <summary>Gets another command line to run instead of this program.</summary>
    public string? CommandLine { get; init; }

    /// <summary>Gets a self-relative security descriptor for the process and its first thread.</summary>
    public byte[]? ProcessSecurity { get; init; }

    /// <summary>Gets a job object that the process joins before it runs.</summary>
    public nint Job { get; init; }
}

/// <summary>
/// Runs this program again under another token with CreateProcessAsUserW. The child talks back over inherited
/// anonymous pipes; its standard error goes to the same pipe, so that runtime start failures are seen.
/// </summary>
internal sealed unsafe class ChildProcess : IDisposable
{
    public const uint NoWindow = 0x08000000;
    public const uint Detached = 0x00000008;
    private const uint Suspended = 0x00000004;
    private const uint UnicodeEnvironment = 0x00000400;
    private const uint UseStandardHandles = 0x00000100;

    private readonly Task<List<string>> _lines;

    private ChildProcess(nint process, uint id, AnonymousPipeServerStream input, AnonymousPipeServerStream output)
    {
        Handle = process;
        Id = id;
        Input = input;
        Output = output;
        Writer = new StreamWriter(input) { AutoFlush = true };

        // Read while the child runs, or a child with much output would block on a full pipe.
        _lines = Task.Run(() =>
        {
            List<string> lines = [];
            using StreamReader reader = new(output, leaveOpen: true);
            while (reader.ReadLine() is { } line)
            {
                lines.Add(line);
            }

            return lines;
        });
    }

    public nint Handle { get; }

    public uint Id { get; }

    /// <summary>Gets the stream that writes to the child.</summary>
    public AnonymousPipeServerStream Input { get; }

    /// <summary>Gets the line writer of <see cref="Input"/>.</summary>
    public StreamWriter Writer { get; }

    /// <summary>Gets the stream that reads from the child.</summary>
    public AnonymousPipeServerStream Output { get; }

    /// <summary>Starts "child mode inHandle outHandle" as the token, or prints why it did not start.</summary>
    public static ChildProcess? Start(SafeAccessTokenHandle token, string mode, ChildOptions? options = null)
    {
        options ??= new ChildOptions();
        AnonymousPipeServerStream input = new(PipeDirection.Out, HandleInheritability.Inheritable);
        AnonymousPipeServerStream output = new(PipeDirection.In, HandleInheritability.Inheritable);
        nint outputClient = output.ClientSafePipeHandle.DangerousGetHandle();
        string executable = Environment.ProcessPath!;
        string text = options.CommandLine
            ?? $"\"{executable}\" child {mode} {input.GetClientHandleAsString()} {output.GetClientHandleAsString()}";
        char[] commandLine = (text + "\0").ToCharArray();

        if (!Native.CreateEnvironmentBlock(out nint environment, token, false))
        {
            Log.Line($"  CreateEnvironmentBlock: {Log.LastError()}");
        }

        try
        {
            fixed (char* commandPointer = commandLine)
            fixed (char* desktopPointer = options.Desktop)
            fixed (byte* descriptor = options.ProcessSecurity)
            {
                Native.SecurityAttributes security = new()
                {
                    Length = (uint)sizeof(Native.SecurityAttributes),
                    Descriptor = (nint)descriptor,
                };
                nint securityPointer = descriptor is null ? 0 : (nint)(&security);
                Native.StartupInfo startup = new()
                {
                    Size = (uint)sizeof(Native.StartupInfo),
                    Desktop = (nint)desktopPointer,
                    Flags = UseStandardHandles,
                    StdOutput = outputClient,
                    StdError = outputClient,
                };
                uint flags = options.Flags | UnicodeEnvironment | (options.Job != 0 ? Suspended : 0);
                bool started = Native.CreateProcessAsUserW(
                    token, null, commandPointer, securityPointer, securityPointer, true, flags, environment,
                    AppContext.BaseDirectory, &startup, out Native.ProcessInformation information);
                int error = Marshal.GetLastPInvokeError();
                if (!started)
                {
                    Log.Line($"  CreateProcessAsUserW: {Log.Error(error)}");
                    input.Dispose();
                    output.Dispose();
                    return null;
                }

                Log.Line($"  CreateProcessAsUserW: ok pid={information.ProcessId}");
                if (options.Job != 0)
                {
                    Log.Check("AssignProcessToJobObject", Native.AssignProcessToJobObject(options.Job, information.Process));
                    Native.ResumeThread(information.Thread);
                }

                Native.CloseHandle(information.Thread);
                input.DisposeLocalCopyOfClientHandle();
                output.DisposeLocalCopyOfClientHandle();
                return new ChildProcess(information.Process, information.ProcessId, input, output);
            }
        }
        finally
        {
            if (environment != 0)
            {
                Native.DestroyEnvironmentBlock(environment);
            }
        }
    }

    /// <summary>Waits for the child, prints its exit code and output, and returns the exit code.</summary>
    public uint Finish(bool print = true)
    {
        if (Native.WaitForSingleObject(Handle, 40_000) != 0)
        {
            Log.Line("  child did not end within 40 s; terminating it");
            Native.TerminateProcess(Handle, 1);
            Native.WaitForSingleObject(Handle, 10_000);
        }

        Native.GetExitCodeProcess(Handle, out uint exitCode);
        if (print)
        {
            Log.Line($"  child exit code: 0x{exitCode:X8}");
            if (_lines.Wait(10_000))
            {
                foreach (string line in _lines.Result)
                {
                    Log.Line($"    child: {line}");
                }
            }
        }

        return exitCode;
    }

    public void Dispose()
    {
        Log.Step("close child pipes", () =>
        {
            Writer.Dispose();
            Output.Dispose();
        });
        Native.CloseHandle(Handle);
    }
}
