using System.Security.AccessControl;
using System.Security.Principal;

namespace WindowsTrials;

/// <summary>Grants access on winsta0 and its default desktop, always on top of the DACLs found at the start.</summary>
internal sealed unsafe class Desktop : IDisposable
{
    private readonly nint _station;
    private readonly nint _desktop;
    private readonly byte[] _stationOriginal;
    private readonly byte[] _desktopOriginal;

    private Desktop(nint station, nint desktop)
    {
        _station = station;
        _desktop = desktop;
        _stationOriginal = Read(station);
        _desktopOriginal = Read(desktop);
    }

    public static Desktop? Open()
    {
        const uint readControlWriteDac = 0x00060000;
        nint station = Native.OpenWindowStationW("winsta0", false, readControlWriteDac);
        if (station == 0)
        {
            Log.Line($"  OpenWindowStationW: {Log.LastError()}");
            return null;
        }

        nint previous = Native.GetProcessWindowStation();
        if (!Log.Check("SetProcessWindowStation(winsta0)", Native.SetProcessWindowStation(station)))
        {
            return null;
        }

        nint desktop = Native.OpenDesktopW("default", 0, false, readControlWriteDac);
        int error = System.Runtime.InteropServices.Marshal.GetLastPInvokeError();
        Native.SetProcessWindowStation(previous);
        if (desktop == 0)
        {
            Log.Line($"  OpenDesktopW: {Log.Error(error)}");
            return null;
        }

        return new Desktop(station, desktop);
    }

    /// <summary>Replaces the grant of the SID; a mask of zero grants nothing.</summary>
    public void Grant(SecurityIdentifier sid, uint stationMask, uint desktopMask)
    {
        Write(_station, _stationOriginal, sid, stationMask);
        Write(_desktop, _desktopOriginal, sid, desktopMask);
    }

    public void Dispose()
    {
        Set(_station, _stationOriginal);
        Set(_desktop, _desktopOriginal);
    }

    private static byte[] Read(nint handle)
    {
        uint information = 4; // DACL_SECURITY_INFORMATION
        Native.GetUserObjectSecurity(handle, &information, null, 0, out uint needed);
        byte[] bytes = new byte[needed];
        fixed (byte* pointer = bytes)
        {
            if (!Native.GetUserObjectSecurity(handle, &information, pointer, needed, out _))
            {
                throw new InvalidOperationException($"GetUserObjectSecurity: {Log.LastError()}");
            }
        }

        return bytes;
    }

    private static void Set(nint handle, byte[] descriptor)
    {
        uint information = 4;
        fixed (byte* pointer = descriptor)
        {
            if (!Native.SetUserObjectSecurity(handle, &information, pointer))
            {
                Log.Line($"  SetUserObjectSecurity: {Log.LastError()}");
            }
        }
    }

    private static void Write(nint handle, byte[] original, SecurityIdentifier sid, uint mask)
    {
        RawSecurityDescriptor descriptor = new(original, 0);
        if (mask != 0)
        {
            RawAcl acl = descriptor.DiscretionaryAcl ?? new RawAcl(2, 1);
            acl.InsertAce(acl.Count, new CommonAce(AceFlags.None, AceQualifier.AccessAllowed, unchecked((int)mask), sid, false, null));
            descriptor.DiscretionaryAcl = acl;
        }

        byte[] updated = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(updated, 0);
        Set(handle, updated);
    }
}
