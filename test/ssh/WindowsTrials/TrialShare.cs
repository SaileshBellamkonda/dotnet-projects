using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>A temporary share on this machine, to see what a token reaches over SMB.</summary>
internal sealed unsafe class TrialShare : IDisposable
{
    private const string ShareName = "gbtshare";

    private TrialShare()
    {
    }

    /// <summary>Gets the UNC path of the file in the share.</summary>
    public string FilePath { get; } = $@"\\{Environment.MachineName}\{ShareName}\file.txt";

    public static TrialShare? Create()
    {
        string folder = Path.Combine(AppContext.BaseDirectory, "share");
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "file.txt"), "share content");
        fixed (char* name = ShareName)
        fixed (char* path = folder)
        {
            Native.ShareInfo2 info = new() { NetName = (nint)name, Type = 0, MaxUses = uint.MaxValue, Path = (nint)path };
            int status = Native.NetShareAdd(null, 2, &info, out uint parameter);
            if (status != 0)
            {
                Log.Line($"  NetShareAdd: {Log.Error(status)} parameter={parameter}");
                return null;
            }
        }

        return new TrialShare();
    }

    /// <summary>Reads the file through the share while impersonating the token.</summary>
    public void Probe(string label, SafeAccessTokenHandle token) =>
        Log.Step($"share read as {label}", () => WindowsIdentity.RunImpersonated(token, () =>
        {
            File.ReadAllText(FilePath);
            Log.Line($"  share read as {label}: ok");
        }));

    public void Dispose()
    {
        int status = Native.NetShareDel(null, ShareName, 0);
        if (status != 0)
        {
            Log.Line($"  cleanup NetShareDel: {Log.Error(status)}");
        }
    }
}
