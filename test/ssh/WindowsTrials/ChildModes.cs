using System.IO.Pipes;
using System.Net.Sockets;
using System.Security.Principal;
using System.Text;

namespace WindowsTrials;

/// <summary>What the program does when it was started as another account: "mode inHandle outHandle".</summary>
internal static class ChildModes
{
    public static int Run(string[] args)
    {
        using AnonymousPipeClientStream input = new(PipeDirection.In, args[1]);
        using AnonymousPipeClientStream output = new(PipeDirection.Out, args[2]);
        using StreamWriter writer = new(output) { AutoFlush = true };
        try
        {
            using WindowsIdentity identity = WindowsIdentity.GetCurrent();
            writer.WriteLine($"identity={identity.Name} session={System.Diagnostics.Process.GetCurrentProcess().SessionId} " +
                $"userprofile={Environment.GetEnvironmentVariable("USERPROFILE")} " +
                $"adminEnabled={new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)}");
            if (args[0] == "socket")
            {
                Socket(input, writer);
            }

            return 0;
        }
        catch (Exception exception)
        {
            writer.WriteLine(exception.ToString());
            return 2;
        }
    }

    private static void Socket(Stream input, StreamWriter writer)
    {
        using StreamReader reader = new(input);
        SocketInformation information = new()
        {
            Options = (SocketInformationOptions)int.Parse(reader.ReadLine()!, System.Globalization.CultureInfo.InvariantCulture),
            ProtocolInformation = Convert.FromBase64String(reader.ReadLine()!),
        };
        using Socket socket = new(information);
        writer.WriteLine($"socket adopted: connected={socket.Connected} remote={socket.RemoteEndPoint}");
        using NetworkStream stream = new(socket, ownsSocket: false);
        byte[] buffer = new byte[4];
        // An asynchronous read proves the handle can be bound to this process's completion port.
        ValueTask read = stream.ReadExactlyAsync(buffer);
        read.AsTask().GetAwaiter().GetResult();
        writer.WriteLine($"received {Encoding.ASCII.GetString(buffer)}");
        stream.WriteAsync("pong"u8.ToArray()).AsTask().GetAwaiter().GetResult();
        writer.WriteLine("sent pong");
    }
}
