using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// The runtime and CNG under a restricted, low-integrity LocalService token, and whether two such processes can open
/// each other. The restricting SIDs are loosened step by step.
/// </summary>
internal static class TrialS7
{
    // Only SYSTEM; the second also takes away the implicit rights of the owner (OWNER RIGHTS, S-1-3-4).
    private const string SystemOnly = "D:P(A;;GA;;;SY)";
    private const string SystemOnlyNoOwner = "D:P(A;;GA;;;SY)(A;;RC;;;S-1-3-4)";

    public static void Run()
    {
        Tokens.Enable("SeAssignPrimaryTokenPrivilege");
        Tokens.Enable("SeIncreaseQuotaPrivilege");
        using SafeAccessTokenHandle? service = Restricted.ServicePrimary();
        if (service is null)
        {
            return;
        }

        string? logon = TokenShaping.LogonSid(service);
        Log.Line($"[S7] logon SID of the service token: {logon ?? "(none)"}");
        List<string> wide = [Restricted.Own, Restricted.RestrictedCode, Restricted.Everyone, Restricted.Users];
        if (logon is not null)
        {
            wide.Add(logon);
        }

        Case("no restricting SID, no process DACL (control)", service, 0, [], null);
        Case("no restricting SID", service, 0, [], SystemOnly);
        Case("no restricting SID, owner rights removed", service, 0, [], SystemOnlyNoOwner);
        Case("write-restricted, own SID", service, TokenShaping.WriteRestricted, [Restricted.Own], SystemOnlyNoOwner);
        Case("restricting: own SID", service, 0, [Restricted.Own], SystemOnlyNoOwner);
        Case("restricting: own, RESTRICTED", service, 0, [Restricted.Own, Restricted.RestrictedCode], SystemOnlyNoOwner);
        Case("restricting: own, RESTRICTED, Everyone", service, 0, [Restricted.Own, Restricted.RestrictedCode, Restricted.Everyone], SystemOnlyNoOwner);
        Case("restricting: own, RESTRICTED, Everyone, Users, logon", service, 0, [.. wide], SystemOnlyNoOwner);
    }

    private static void Case(string label, SafeAccessTokenHandle service, uint flags, string[] restrict, string? processSddl)
    {
        Log.Line($"[S7] case: {label}");
        using SafeAccessTokenHandle? token = Restricted.Token(service, flags, restrict);
        if (token is null)
        {
            return;
        }

        nint firstJob = Restricted.Job();
        nint secondJob = Restricted.Job();
        ChildOptions Options(nint job) => new()
        {
            Flags = ChildProcess.Detached,
            Job = job,
            ProcessSecurity = processSddl is null ? null : TokenShaping.Descriptor(processSddl),
        };

        try
        {
            using ChildProcess? sleeper = ChildProcess.Start(token, "sleeper", Options(firstJob));
            using ChildProcess? probe = ChildProcess.Start(token, "probe", Options(secondJob));
            if (probe is null || sleeper is null)
            {
                return;
            }

            Log.Step("drive the probe", () =>
            {
                using Socket listener = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                listener.Bind(new IPEndPoint(IPAddress.Loopback, 0));
                listener.Listen();
                using Socket client = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
                client.Connect(listener.LocalEndPoint!);
                Socket accepted = listener.Accept();
                probe.Writer.WriteLine(sleeper.Id);
                probe.Writer.WriteLine(Environment.ProcessId);
                SocketInformation information = accepted.DuplicateAndClose((int)probe.Id);
                probe.Writer.WriteLine((int)information.Options);
                probe.Writer.WriteLine(Convert.ToBase64String(information.ProtocolInformation));
                client.ReceiveTimeout = 15_000;
                client.Send("ping"u8);
                byte[] reply = new byte[4];
                int received = client.Receive(reply);
                Log.Line($"  parent received {Encoding.ASCII.GetString(reply, 0, received)}");
            });
            probe.Finish();
            Log.Step("release the sleeper", () => sleeper.Writer.WriteLine("end"));
            sleeper.Finish();
        }
        finally
        {
            Native.CloseHandle(firstJob);
            Native.CloseHandle(secondJob);
        }
    }
}
