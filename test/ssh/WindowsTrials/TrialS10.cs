using System.IO.Pipes;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// Hands a connected named pipe instance from SYSTEM to a restricted LocalService process, which then uses it
/// asynchronously. A second case hands over an instance the parent had already bound to its completion port.
/// </summary>
internal static class TrialS10
{
    public static void Run()
    {
        Tokens.Enable("SeAssignPrimaryTokenPrivilege");
        Tokens.Enable("SeIncreaseQuotaPrivilege");
        using SafeAccessTokenHandle? service = Restricted.ServicePrimary();
        using SafeAccessTokenHandle? token = service is null ? null : Restricted.Token(service, 0, []);
        if (token is null)
        {
            return;
        }

        Log.Line("[S10] case: overlapped instance never bound in the parent");
        Log.Step("unbound", () => Unbound(token));
        Log.Line("[S10] case: instance already used asynchronously by the parent (expected to fail)");
        Log.Step("bound", () => Bound(token));
    }

    public static void Child(StreamReader reader)
    {
        nint value = nint.Parse(reader.ReadLine()!, System.Globalization.CultureInfo.InvariantCulture);
        using SafePipeHandle handle = new(value, ownsHandle: true);
        using NamedPipeServerStream pipe = new(PipeDirection.InOut, isAsync: true, isConnected: true, handle);
        byte[] buffer = new byte[4];
        ValueTask read = pipe.ReadExactlyAsync(buffer);
        Log.Line($"asynchronous read started, completed={read.IsCompleted}");
        read.AsTask().GetAwaiter().GetResult();
        Log.Line($"received {Encoding.ASCII.GetString(buffer)}");
        pipe.WriteAsync("pong"u8.ToArray()).AsTask().GetAwaiter().GetResult();
        Log.Line("sent pong");
    }

    private static void Unbound(SafeAccessTokenHandle token)
    {
        string name = $"gbt-{Guid.NewGuid():N}";
        // PIPE_ACCESS_DUPLEX | FILE_FLAG_OVERLAPPED | FILE_FLAG_FIRST_PIPE_INSTANCE, byte mode.
        using SafeFileHandle server = Native.CreateNamedPipeW($@"\\.\pipe\{name}", 0x3 | 0x40000000 | 0x00080000, 0, 1, 4096, 4096, 0, 0);
        if (server.IsInvalid)
        {
            Log.Line($"  CreateNamedPipeW: {Log.LastError()}");
            return;
        }

        // A client that connects before ConnectNamedPipe leaves a good connection, so nothing binds the handle here.
        using NamedPipeClientStream client = new(".", name, PipeDirection.InOut);
        client.Connect(10_000);
        HandOver(token, server.DangerousGetHandle(), client, server);
    }

    private static void Bound(SafeAccessTokenHandle token)
    {
        string name = $"gbt-{Guid.NewGuid():N}";
        using NamedPipeServerStream server = new(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        using NamedPipeClientStream client = new(".", name, PipeDirection.InOut);
        Task waiting = server.WaitForConnectionAsync();
        client.Connect(10_000);
        waiting.GetAwaiter().GetResult();
        HandOver(token, server.SafePipeHandle.DangerousGetHandle(), client, server.SafePipeHandle);
    }

    private static void HandOver(SafeAccessTokenHandle token, nint handle, NamedPipeClientStream client, System.Runtime.InteropServices.SafeHandle original)
    {
        using ChildProcess? child = ChildProcess.Start(token, "pipe", new ChildOptions { Flags = ChildProcess.Detached });
        if (child is null)
        {
            return;
        }

        // DUPLICATE_SAME_ACCESS.
        if (!Log.Check("DuplicateHandle into the child",
            Native.DuplicateHandle(Native.GetCurrentProcess(), handle, child.Handle, out nint inChild, 0, false, 2)))
        {
            child.Writer.Close();
            child.Finish();
            return;
        }

        original.Dispose();
        child.Writer.WriteLine(inChild);
        Log.Step("parent talks", () =>
        {
            client.Write("ping"u8);
            byte[] reply = new byte[4];
            Task<int> read = client.ReadAtLeastAsync(reply, 4, throwOnEndOfStream: false).AsTask();
            string outcome = read.Wait(15_000) ? Encoding.ASCII.GetString(reply, 0, read.Result) : "(nothing within 15 s)";
            Log.Line($"  parent received {outcome}");
        });
        child.Finish();
    }
}
