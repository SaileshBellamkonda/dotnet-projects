using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>Things only an administrator may do, tried by a child process.</summary>
internal static class AdminChecks
{
    public static void Run()
    {
        Log.Step("own token", () =>
        {
            if (Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TokenAllAccess, out SafeAccessTokenHandle token))
            {
                using (token)
                {
                    Tokens.Describe("own", token);
                }
            }
        });
        Attempt("create a file in System32", () =>
        {
            string path = Path.Combine(Environment.SystemDirectory, $"gbt-{Environment.ProcessId}.txt");
            File.WriteAllText(path, "x");
            File.Delete(path);
        });
        Attempt("create a key in HKLM\\SOFTWARE", () =>
        {
            using RegistryKey key = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\gbtrial");
            Registry.LocalMachine.DeleteSubKey(@"SOFTWARE\gbtrial", throwOnMissingSubKey: false);
        });
        Attempt("open the service manager to create services", () =>
        {
            nint manager = Native.OpenSCManagerW(null, null, 0x0002);
            if (manager == 0)
            {
                throw new InvalidOperationException(Log.LastError());
            }

            Native.CloseServiceHandle(manager);
        });
        Attempt("open the first physical disk", () =>
        {
            using SafeFileHandle disk = File.OpenHandle(@"\\.\PhysicalDrive0", FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        });
        Attempt("write in the own profile", () =>
        {
            string path = Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE")!, "gbt-own.txt");
            File.WriteAllText(path, "x");
            File.Delete(path);
        });
    }

    private static void Attempt(string what, Action action)
    {
        try
        {
            action();
            Log.Line($"ALLOWED {what}");
        }
        catch (Exception exception)
        {
            Log.Line($"refused {what}: {exception.Message}");
        }
    }
}
