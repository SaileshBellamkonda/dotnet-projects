using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>Runs programs in a pseudo-console, and with plain pipes, from a process that runs as the account.</summary>
internal static partial class PtyChecks
{
    public static void Run()
    {
        Log.Line($"user32 loads: {NativeLibrary.TryLoad("user32.dll", out _)}");
        foreach ((string command, string? input) in ((string, string?)[])
        [
            ("cmd.exe /c echo pty-ok", null),
            ("whoami.exe", null),
            ("powershell.exe -NoProfile -NonInteractive -Command \"'ps-ok'\"", null),
            ("cmd.exe", "echo typed-ok\r\nexit\r\n"),
        ])
        {
            Log.Step($"pty {command}", () => Pty(command, input));
            if (input is null)
            {
                Log.Step($"pipes {command}", () => Piped(command));
            }
        }
    }

    private static void Piped(string command)
    {
        int space = command.IndexOf(' ', StringComparison.Ordinal);
        ProcessStartInfo start = new(space < 0 ? command : command[..space], space < 0 ? "" : command[(space + 1)..])
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = true,
        };
        using Process process = Process.Start(start)!;
        process.StandardInput.Close();
        Task<string> output = process.StandardOutput.ReadToEndAsync();
        if (!process.WaitForExit(20_000))
        {
            process.Kill();
        }

        Log.Line($"pipes [{command}] exit 0x{process.ExitCode:X8} output={Clean(output.Result)}");
    }

    private static unsafe void Pty(string command, string? input)
    {
        if (!Native.CreatePipe(out SafeFileHandle consoleInput, out SafeFileHandle ourInput, 0, 0)
            || !Native.CreatePipe(out SafeFileHandle ourOutput, out SafeFileHandle consoleOutput, 0, 0))
        {
            Log.Line($"CreatePipe: {Log.LastError()}");
            return;
        }

        const uint size = 80 | (25 << 16);
        int result = Native.CreatePseudoConsole(size, consoleInput, consoleOutput, 0, out nint console);
        consoleInput.Dispose();
        consoleOutput.Dispose();
        if (result != 0)
        {
            Log.Line($"CreatePseudoConsole: hresult=0x{result:X8}");
            return;
        }

        using FileStream reading = new(ourOutput, FileAccess.Read, 1);
        using FileStream writing = new(ourInput, FileAccess.Write, 1);
        Task<string> output = Task.Run(() =>
        {
            using MemoryStream all = new();
            try
            {
                reading.CopyTo(all, 4096);
            }
            catch (IOException)
            {
                // The pipe breaks when the pseudo-console closes.
            }

            return Encoding.UTF8.GetString(all.ToArray());
        });

        nuint listSize = 0;
        Native.InitializeProcThreadAttributeList(0, 1, 0, ref listSize);
        nint list = Marshal.AllocHGlobal((int)listSize);
        try
        {
            // PROC_THREAD_ATTRIBUTE_PSEUDOCONSOLE takes the console handle itself as the value.
            if (!Native.InitializeProcThreadAttributeList(list, 1, 0, ref listSize)
                || !Native.UpdateProcThreadAttribute(list, 0, 0x00020016, console, (nuint)sizeof(nint), 0, 0))
            {
                Log.Line($"attribute list: {Log.LastError()}");
                return;
            }

            // STARTF_USESTDHANDLES with null handles keeps the parent's redirected handles out of the program.
            Native.StartupInfoEx startup = new()
            {
                Startup = new Native.StartupInfo { Size = (uint)sizeof(Native.StartupInfoEx), Flags = 0x100 },
                AttributeList = list,
            };
            char[] commandLine = (command + "\0").ToCharArray();
            fixed (char* pointer = commandLine)
            {
                if (!Native.CreateProcessW(0, pointer, 0, 0, false, 0x00080000, 0, 0, &startup, out Native.ProcessInformation information))
                {
                    Log.Line($"CreateProcessW [{command}]: {Log.LastError()}");
                    return;
                }

                Log.Line($"ResizePseudoConsole: hresult=0x{Native.ResizePseudoConsole(console, 100 | (40 << 16)):X8}");
                if (input is not null)
                {
                    Thread.Sleep(1000);
                    writing.Write(Encoding.ASCII.GetBytes(input));
                    writing.Flush();
                }

                if (Native.WaitForSingleObject(information.Process, 20_000) != 0)
                {
                    Log.Line("program did not end within 20 s");
                    Native.TerminateProcess(information.Process, 1);
                }

                Native.GetExitCodeProcess(information.Process, out uint exitCode);
                Native.CloseHandle(information.Thread);
                Native.CloseHandle(information.Process);
                Native.ClosePseudoConsole(console);
                console = 0;
                string text = output.Wait(10_000) ? output.Result : "(no end of output)";
                Log.Line($"pty [{command}] exit 0x{exitCode:X8} output={Clean(text)}");
            }
        }
        finally
        {
            if (console != 0)
            {
                Native.ClosePseudoConsole(console);
            }

            Native.DeleteProcThreadAttributeList(list);
            Marshal.FreeHGlobal(list);
        }
    }

    private static string Clean(string text)
    {
        string clean = Whitespace().Replace(Escapes().Replace(text, " "), " ").Trim();
        return clean.Length <= 400 ? clean : clean[..400];
    }

    [GeneratedRegex(@"\x1B\][^\x07]*\x07|\x1B\[[0-9;?]*[ -/]*[@-~]|\x1B.")]
    private static partial Regex Escapes();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
