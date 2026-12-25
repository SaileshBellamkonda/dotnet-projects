using System.ComponentModel;
using System.Runtime.InteropServices;

namespace WindowsTrials;

/// <summary>Prints trial results, one line per observed fact.</summary>
internal static class Log
{
    /// <summary>Writes one line.</summary>
    public static void Line(string text)
    {
        Console.WriteLine(text);
        Console.Out.Flush();
    }

    /// <summary>Describes a Win32 error code.</summary>
    public static string Error(int code) => $"win32={code} (0x{code:X8}) {new Win32Exception(code).Message}";

    /// <summary>Describes the last Win32 error of a source-generated call.</summary>
    public static string LastError() => Error(Marshal.GetLastPInvokeError());

    /// <summary>Reports the outcome of a call that returns a Boolean and sets the last error.</summary>
    public static bool Check(string step, bool succeeded)
    {
        string outcome = succeeded ? "ok" : LastError();
        Line($"  {step}: {outcome}");
        return succeeded;
    }

    /// <summary>Runs one step and reports an exception as its result.</summary>
    public static void Step(string step, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Line($"  {step}: {exception.GetType().Name} 0x{exception.HResult:X8} {exception.Message}");
        }
    }
}
