using System.Security.Principal;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>
/// S4U logon: does it work for local (and domain) accounts, what token comes back, and what does the token reach
/// (profile folder without loading the profile, SMB, DPAPI) compared with a password logon.
/// </summary>
internal static class TrialS1
{
    public static void Run(string? domainAccount)
    {
        Tokens.Enable("SeImpersonatePrivilege");
        using TrialShare? share = TrialShare.Create();
        foreach (bool administrator in (bool[])[false, true])
        {
            string kind = administrator ? "local administrator" : "local user";
            Log.Line($"[S1] case: {kind}");
            using TestAccount account = TestAccount.Create(administrator);
            LocalAccount(account, share);
        }

        Log.Line("[S1] case: unknown local account");
        S4u.Logon("gbtnobody", Environment.MachineName, S4u.Msv1Package, Native.LogonNetwork, trusted: true)?.Dispose();

        if (domainAccount is null)
        {
            Log.Line("[S1] case: domain account: SKIPPED (no --account; this machine has no domain)");
        }
        else
        {
            DomainAccount(domainAccount, share);
        }
    }

    private static void LocalAccount(TestAccount account, TrialShare? share)
    {
        string machine = Environment.MachineName;

        Log.Line("[S1] before the account has a profile");
        using (SafeAccessTokenHandle? early = S4u.Logon(account.Name, machine, S4u.Msv1Package, Native.LogonNetwork, trusted: true))
        {
            if (early is not null)
            {
                Tokens.ProfileDirectory(early);
            }
        }

        // A profile with a marker file and a DPAPI blob is made with a password logon, for the S4U token to read.
        Log.Line("[S1] make the profile with a password logon (network cleartext)");
        string? marker = null;
        byte[]? blob = null;
        using SafeAccessTokenHandle? password = account.Logon(Native.LogonNetworkCleartext, out int error);
        if (password is null)
        {
            Log.Line($"  LogonUserW: {Log.Error(error)}");
        }
        else
        {
            Tokens.WithProfile(password, account.Name, () =>
            {
                string? directory = Tokens.ProfileDirectory(password);
                if (directory is null)
                {
                    return;
                }

                Log.Step("password token: write marker and protect", () => WindowsIdentity.RunImpersonated(password, () =>
                {
                    marker = Path.Combine(directory, "gbt-marker.txt");
                    File.WriteAllText(marker, "marker");
                    blob = Tokens.Dpapi("CryptProtectData (password token, profile loaded)", Encoding.UTF8.GetBytes("secret"), protect: true);
                }));
            });
        }

        Log.Line("[S1] S4U matrix (package, logon type, registration)");
        foreach (string package in (string[])[S4u.Msv1Package, S4u.NegotiatePackage])
        {
            foreach (int logonType in (int[])[Native.LogonNetwork, Native.LogonBatch])
            {
                foreach (bool trusted in (bool[])[true, false])
                {
                    string label = $"{package} type={logonType} trusted={trusted}";
                    Log.Line($" - {label}");
                    using SafeAccessTokenHandle? token = S4u.Logon(account.Name, machine, package, logonType, trusted);
                    if (token is not null)
                    {
                        Tokens.Describe(label, token);
                    }
                }
            }
        }

        Log.Line("[S1] reach of the S4U token (MSV1_0, network, trusted), profile not loaded");
        using SafeAccessTokenHandle? s4u = S4u.Logon(account.Name, machine, S4u.Msv1Package, Native.LogonNetwork, trusted: true);
        if (s4u is not null)
        {
            Reach("S4U", s4u, share, marker, blob);
            using SafeAccessTokenHandle? primary = Tokens.ToPrimary(s4u);
            if (primary is not null)
            {
                Log.Line("[S1] S4U primary token with the profile loaded");
                Tokens.WithProfile(primary, account.Name, () => Reach("S4U profile loaded", primary, share, marker, blob));
            }
        }

        foreach (int logonType in (int[])[Native.LogonNetwork, Native.LogonNetworkCleartext])
        {
            string label = $"password type={logonType}";
            Log.Line($"[S1] comparison: {label}");
            using SafeAccessTokenHandle? token = account.Logon(logonType, out int logonError);
            if (token is null)
            {
                Log.Line($"  LogonUserW: {Log.Error(logonError)}");
                continue;
            }

            Tokens.Describe(label, token);
            Reach(label, token, share, marker, blob);
        }
    }

    private static void DomainAccount(string domainAccount, TrialShare? share)
    {
        int slash = domainAccount.IndexOf('\\', StringComparison.Ordinal);
        string user = slash < 0 ? domainAccount : domainAccount[(slash + 1)..];
        string domain = slash < 0 ? "" : domainAccount[..slash];
        string[] packages = slash < 0
            ? [S4u.NegotiatePackage, S4u.KerberosPackage]
            : [S4u.Msv1Package, S4u.NegotiatePackage, S4u.KerberosPackage];
        foreach (string package in packages)
        {
            Log.Line($"[S1] case: domain account, {package}");
            using SafeAccessTokenHandle? token = S4u.Logon(user, domain, package, Native.LogonNetwork, trusted: true);
            if (token is null)
            {
                continue;
            }

            Tokens.Describe(package, token);
            Tokens.ProfileDirectory(token);
            Reach(package, token, share, marker: null, blob: null);
        }
    }

    private static void Reach(string label, SafeAccessTokenHandle token, TrialShare? share, string? marker, byte[]? blob)
    {
        string? directory = Tokens.ProfileDirectory(token);
        Log.Step($"{label}: files and DPAPI", () => WindowsIdentity.RunImpersonated(token, () =>
        {
            if (directory is not null && marker is not null)
            {
                Log.Step($"{label}: read marker in the profile", () =>
                {
                    File.ReadAllText(marker);
                    Log.Line($"  {label}: read marker in the profile: ok");
                });
            }

            if (blob is not null)
            {
                Tokens.Dpapi($"CryptUnprotectData of the password-made blob ({label})", blob, protect: false);
            }

            Tokens.Dpapi($"CryptProtectData ({label})", Encoding.UTF8.GetBytes("secret"), protect: true);
        }));
        share?.Probe(label, token);
    }
}
