using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// Runs this program again under another token with CreateProcessAsUserW. The child talks back over inherited
/// anonymous pipes.
/// </summary>
internal sealed unsafe class ChildProcess : IDisposable
{
    public const uint NoWindow = 0x08000000;
    public const uint Detached = 0x00000008;
    private const uint UnicodeEnvironment = 0x00000400;

    private readonly nint _process;

    private ChildProcess(nint process, uint id, AnonymousPipeServerStream input, AnonymousPipeServerStream output)
    {
        _process = process;
        Id = id;
        Input = input;
        Output = output;
    }

    public uint Id { get; }

    /// <summary>Gets the stream that writes to the child.</summary>
    public AnonymousPipeServerStream Input { get; }

    /// <summary>Gets the stream that reads from the child.</summary>
    public AnonymousPipeServerStream Output { get; }

    /// <summary>Starts "child mode inHandle outHandle" as the token, or prints why it did not start.</summary>
    public static ChildProcess? Start(SafeAccessTokenHandle token, string mode, string? desktop = null, uint flags = NoWindow)
    {
        AnonymousPipeServerStream input = new(PipeDirection.Out, HandleInheritability.Inheritable);
        AnonymousPipeServerStream output = new(PipeDirection.In, HandleInheritability.Inheritable);
        string executable = Environment.ProcessPath!;
        char[] commandLine = $"\"{executable}\" child {mode} {input.GetClientHandleAsString()} {output.GetClientHandleAsString()}\0".ToCharArray();

        nint environment = 0;
        if (!Native.CreateEnvironmentBlock(out environment, token, false))
        {
            Log.Line($"  CreateEnvironmentBlock: {Log.LastError()}");
        }

        try
        {
            fixed (char* commandPointer = commandLine)
            fixed (char* desktopPointer = desktop)
            {
                Native.StartupInfo startup = new() { Size = (uint)sizeof(Native.StartupInfo), Desktop = (nint)desktopPointer };
                bool started = Native.CreateProcessAsUserW(
                    token, executable, commandPointer, 0, 0, true, flags | UnicodeEnvironment, environment,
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

    /// <summary>Waits for the child, then prints its exit code and output.</summary>
    public void Finish()
    {
        if (Native.WaitForSingleObject(_process, 60_000) != 0)
        {
            Log.Line("  child did not end within 60 s; terminating it");
            Native.TerminateProcess(_process, 1);
            Native.WaitForSingleObject(_process, 10_000);
        }

        Native.GetExitCodeProcess(_process, out uint exitCode);
        Log.Line($"  child exit code: 0x{exitCode:X8}");
        using StreamReader reader = new(Output);
        while (reader.ReadLine() is { } line)
        {
            Log.Line($"    child: {line}");
        }
    }

    public void Dispose()
    {
        Input.Dispose();
        Output.Dispose();
        Native.CloseHandle(_process);
    }
}
