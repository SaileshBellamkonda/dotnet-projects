using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// Socket.DuplicateAndClose of a connected TCP socket from SYSTEM into a process running as LocalService (a plain
/// service token; the restricted token is a separate trial).
/// </summary>
internal static class TrialS8
{
    public static void Run()
    {
        bool loggedOn = Native.LogonUserW("LocalService", "NT AUTHORITY", null, Native.LogonService, 0, out SafeAccessTokenHandle service);
        using (service)
        {
            if (!Log.Check("LogonUserW LocalService (service logon)", loggedOn))
            {
                return;
            }

            Tokens.Enable("SeAssignPrimaryTokenPrivilege");
            Tokens.Enable("SeIncreaseQuotaPrivilege");
            using SafeAccessTokenHandle? primary = Tokens.ToPrimary(service);
            if (primary is null)
            {
                return;
            }

            using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
            listener.Listen();
            using Socket client = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            client.Connect(listener.LocalEndPoint!);
            Socket accepted = listener.Accept();

            using ChildProcess? child = ChildProcess.Start(primary, "socket");
            if (child is null)
            {
                accepted.Dispose();
                return;
            }

            Log.Step("hand over", () =>
            {
                SocketInformation information = accepted.DuplicateAndClose((int)child.Id);
                Log.Line("  DuplicateAndClose: ok");
                using StreamWriter writer = new(child.Input) { AutoFlush = true };
                writer.WriteLine((int)information.Options);
                writer.WriteLine(Convert.ToBase64String(information.ProtocolInformation));
                client.ReceiveTimeout = 30_000;
                client.Send("ping"u8);
                byte[] reply = new byte[4];
                int received = client.Receive(reply);
                Log.Line($"  parent received {Encoding.ASCII.GetString(reply, 0, received)}");
            });
            child.Finish();
        }
    }
}
