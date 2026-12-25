using System.Runtime.Versioning;
using System.Security.Principal;
using WindowsTrials;

[assembly: SupportedOSPlatform("windows")]

// Throwaway program: each run executes one named trial and prints what Windows answered.
// Usage: WindowsTrials <s0|s1|s2|s3|s4|s4a|s4b|s5|s6|s7|s8|s10> [--log <file>] [--account <DOMAIN\user or user@domain>]
// Exit code 0: the trial ran to its end (a refused call is a result, not a failure). 1: the harness broke.
if (args.Length >= 2 && args[0] == "child")
{
    return ChildModes.Run(args[1..]);
}

string trial = args.Length > 0 ? args[0].ToLowerInvariant() : "s0";
string? logPath = Option("--log");
string? account = Option("--account");
StreamWriter? writer = null;
if (logPath is not null)
{
    writer = new StreamWriter(logPath, append: false) { AutoFlush = true };
    Console.SetOut(writer);
    Console.SetError(writer);
}

int exitCode = 0;
try
{
    using WindowsIdentity self = WindowsIdentity.GetCurrent();
    Log.Line($"trial={trial} identity={self.Name} sid={self.User} os={Environment.OSVersion.VersionString} machine={Environment.MachineName}");
    if (self.User?.IsWellKnown(WellKnownSidType.LocalSystemSid) != true)
    {
        Log.Line("FAIL not running as NT AUTHORITY\\SYSTEM");
        exitCode = 1;
    }
    else
    {
        switch (trial)
        {
            case "s0": TrialS0.Run(); break;
            case "s1": TrialS1.Run(account); break;
            case "s2": TrialS2.Run(); break;
            case "s3": TrialS3.Run(); break;
            case "s4": TrialS4.Run(); break;
            case "s4a": TrialS4a.Run(); break;
            case "s4b": TrialS4b.Run(); break;
            case "s5": TrialS5.Run(); break;
            case "s6": TrialS6.Run(); break;
            case "s7": TrialS7.Run(); break;
            case "s10": TrialS10.Run(); break;
            case "s8": TrialS8.Run(); break;
            default:
                Log.Line($"unknown trial {trial}");
                exitCode = 1;
                break;
        }
    }
}
catch (Exception exception)
{
    Log.Line($"FAIL harness exception: {exception}");
    exitCode = 1;
}

Log.Line($"trial={trial} finished exit={exitCode}");
writer?.Dispose();
if (logPath is not null)
{
    await File.WriteAllTextAsync(logPath + ".exit", $"{exitCode}").ConfigureAwait(false);
}

return exitCode;

string? Option(string name)
{
    int index = Array.IndexOf(args, name);
    return index >= 0 && index + 1 < args.Length ? args[index + 1] : null;
}
