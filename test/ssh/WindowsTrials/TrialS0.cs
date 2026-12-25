using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>Proof of the identity the trials run as.</summary>
internal static class TrialS0
{
    public static void Run()
    {
        ProcessStartInfo start = new("whoami.exe", "/all") { RedirectStandardOutput = true, UseShellExecute = false };
        using (Process process = Process.Start(start)!)
        {
            Log.Line(process.StandardOutput.ReadToEnd());
            process.WaitForExit();
        }

        if (Native.OpenProcessToken(Native.GetCurrentProcess(), Native.TokenAllAccess, out SafeAccessTokenHandle token))
        {
            using (token)
            {
                Tokens.Describe("process", token);
            }
        }
    }
}
