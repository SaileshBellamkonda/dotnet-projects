using System.Net;
using System.Net.Security;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// Is NegotiateAuthentication.RemoteIdentity on the accepting side a usable Windows token? Loopback exchange with a
/// local account; Kerberos needs a domain and is not covered here.
/// </summary>
internal static class TrialS3
{
    public static void Run()
    {
        using TestAccount account = TestAccount.Create();
        foreach (string package in (string[])["NTLM", "Negotiate"])
        {
            Log.Line($"[S3] case: {package} loopback");
            Log.Step(package, () => Exchange(package, account));
        }
    }

    private static void Exchange(string package, TestAccount account)
    {
        using NegotiateAuthentication client = new(new NegotiateAuthenticationClientOptions
        {
            Package = package,
            Credential = new NetworkCredential(account.Name, account.Password, Environment.MachineName),
            TargetName = $"host/{Environment.MachineName}",
            AllowedImpersonationLevel = TokenImpersonationLevel.Impersonation,
        });
        using NegotiateAuthentication server = new(new NegotiateAuthenticationServerOptions { Package = package });

        byte[]? fromClient = client.GetOutgoingBlob(default(ReadOnlySpan<byte>), out NegotiateAuthenticationStatusCode clientStatus);
        NegotiateAuthenticationStatusCode serverStatus = NegotiateAuthenticationStatusCode.ContinueNeeded;
        for (int round = 0; round < 8 && fromClient is { Length: > 0 }; round++)
        {
            byte[]? fromServer = server.GetOutgoingBlob(fromClient, out serverStatus);
            if (serverStatus > NegotiateAuthenticationStatusCode.ContinueNeeded || fromServer is not { Length: > 0 })
            {
                break;
            }

            fromClient = client.GetOutgoingBlob(fromServer, out clientStatus);
        }

        Log.Line($"  client={clientStatus} server={serverStatus} authenticated={server.IsAuthenticated}");
        if (!server.IsAuthenticated)
        {
            return;
        }

        Log.Line($"  RemoteIdentity type={server.RemoteIdentity.GetType().FullName} name={server.RemoteIdentity.Name} " +
            $"package={server.Package} impersonation={server.ImpersonationLevel}");
        if (server.RemoteIdentity is not WindowsIdentity identity)
        {
            Log.Line("  RemoteIdentity is not a WindowsIdentity");
            return;
        }

        SafeAccessTokenHandle token = identity.AccessToken;
        Tokens.Describe($"{package} RemoteIdentity", token);
        using SafeAccessTokenHandle? primary = Tokens.ToPrimary(token);
        Log.Step("impersonate and read", () => WindowsIdentity.RunImpersonated(token, () =>
        {
            Directory.GetFiles(Environment.SystemDirectory, "ntdll.dll");
            Log.Line("  impersonate and read: ok");
        }));
    }
}
