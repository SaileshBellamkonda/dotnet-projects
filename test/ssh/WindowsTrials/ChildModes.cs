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
        using StreamReader reader = new(input);
        using StreamWriter writer = new(output) { AutoFlush = true };

        // Log lines of shared helpers go to the parent too.
        Console.SetOut(writer);
        try
        {
            Identity();
            switch (args[0])
            {
                case "socket": AdoptSocket(reader); break;
                case "admintest": AdminChecks.Run(); break;
                case "pty": PtyChecks.Run(); break;
                case "sleeper":
                    Log.Line("ready");
                    reader.ReadLine();
                    break;
                case "probe": RestrictedChecks.Run(reader); break;
                case "pipe": TrialS10.Child(reader); break;
                default: break;
            }

            return 0;
        }
        catch (Exception exception)
        {
            Log.Line(exception.ToString());
            return 2;
        }
    }

    public static void AdoptSocket(StreamReader reader)
    {
        SocketInformation information = new()
        {
            Options = (SocketInformationOptions)int.Parse(reader.ReadLine()!, System.Globalization.CultureInfo.InvariantCulture),
            ProtocolInformation = Convert.FromBase64String(reader.ReadLine()!),
        };
        using Socket socket = new(information);
        Log.Line($"socket adopted: connected={socket.Connected}");
        using NetworkStream stream = new(socket, ownsSocket: false);
        byte[] buffer = new byte[4];
        // An asynchronous read proves the handle can be bound to this process's completion port.
        stream.ReadExactlyAsync(buffer).AsTask().GetAwaiter().GetResult();
        Log.Line($"received {Encoding.ASCII.GetString(buffer)}");
        stream.WriteAsync("pong"u8.ToArray()).AsTask().GetAwaiter().GetResult();
        Log.Line("sent pong");
    }

    private static void Identity() => Log.Step("identity", () =>
    {
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        Log.Line($"identity={identity.Name} userprofile={Environment.GetEnvironmentVariable("USERPROFILE")} " +
            $"adminEnabled={new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator)}");
    });
}
