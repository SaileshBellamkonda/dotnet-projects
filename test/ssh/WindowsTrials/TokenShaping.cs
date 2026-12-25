using System.Security.AccessControl;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>CreateRestrictedToken, integrity level, default DACL and token group helpers.</summary>
internal static unsafe class TokenShaping
{
    public const uint DisableMaxPrivilege = 0x1;
    public const uint LuaToken = 0x4;
    public const uint WriteRestricted = 0x8;
    public const string LowIntegrity = "S-1-16-4096";
    public const string MediumIntegrity = "S-1-16-8192";

    public static SafeAccessTokenHandle? Restrict(SafeAccessTokenHandle token, uint flags, string[] disable, string[] restrict)
    {
        List<byte[]> buffers = [];
        List<System.Runtime.InteropServices.GCHandle> pins = [];
        try
        {
            Native.SidAndAttributes[] disabled = Entries(disable, buffers, pins);
            Native.SidAndAttributes[] restricting = Entries(restrict, buffers, pins);
            fixed (Native.SidAndAttributes* disabledPointer = disabled)
            fixed (Native.SidAndAttributes* restrictingPointer = restricting)
            {
                bool succeeded = Native.CreateRestrictedToken(
                    token, flags, (uint)disabled.Length, disabledPointer, 0, null,
                    (uint)restricting.Length, restrictingPointer, out SafeAccessTokenHandle result);
                if (Log.Check("CreateRestrictedToken", succeeded))
                {
                    return result;
                }

                result.Dispose();
                return null;
            }
        }
        finally
        {
            foreach (System.Runtime.InteropServices.GCHandle pin in pins)
            {
                pin.Free();
            }
        }
    }

    public static void SetIntegrity(SafeAccessTokenHandle token, string level)
    {
        byte[] sid = Binary(level);
        fixed (byte* pointer = sid)
        {
            // TOKEN_MANDATORY_LABEL with SE_GROUP_INTEGRITY.
            Native.SidAndAttributes label = new() { Sid = (nint)pointer, Attributes = 0x20 };
            Log.Check($"SetTokenInformation integrity {level}",
                Native.SetTokenInformation(token, 25, &label, (uint)(sizeof(Native.SidAndAttributes) + sid.Length)));
        }
    }

    /// <summary>Makes the user the owner of objects the token creates, and sets their default DACL.</summary>
    public static void SetOwnerAndDefaultDacl(SafeAccessTokenHandle token, string owner, string sddl)
    {
        byte[] sid = Binary(owner);
        RawAcl acl = new RawSecurityDescriptor(sddl).DiscretionaryAcl!;
        byte[] aclBytes = new byte[acl.BinaryLength];
        acl.GetBinaryForm(aclBytes, 0);
        fixed (byte* sidPointer = sid)
        fixed (byte* aclPointer = aclBytes)
        {
            nint value = (nint)aclPointer;
            Log.Check("SetTokenInformation default DACL", Native.SetTokenInformation(token, 6, &value, (uint)sizeof(nint)));
            value = (nint)sidPointer;
            Log.Check("SetTokenInformation owner", Native.SetTokenInformation(token, 4, &value, (uint)sizeof(nint)));
        }
    }

    /// <summary>Gets the logon session SID of the token, when it has one.</summary>
    public static string? LogonSid(SafeAccessTokenHandle token)
    {
        Native.GetTokenInformation(token, 2, null, 0, out uint needed);
        byte[] buffer = new byte[needed];
        fixed (byte* pointer = buffer)
        {
            if (!Native.GetTokenInformation(token, 2, pointer, needed, out _))
            {
                return null;
            }

            uint count = *(uint*)pointer;
            Native.SidAndAttributes* groups = (Native.SidAndAttributes*)(pointer + sizeof(nint));
            for (int i = 0; i < count; i++)
            {
                if ((groups[i].Attributes & 0xC0000000) == 0xC0000000)
                {
                    return new SecurityIdentifier(groups[i].Sid).Value;
                }
            }
        }

        return null;
    }

    public static byte[] Descriptor(string sddl)
    {
        RawSecurityDescriptor descriptor = new(sddl);
        byte[] bytes = new byte[descriptor.BinaryLength];
        descriptor.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static byte[] Binary(string value)
    {
        SecurityIdentifier sid = new(value);
        byte[] bytes = new byte[sid.BinaryLength];
        sid.GetBinaryForm(bytes, 0);
        return bytes;
    }

    private static Native.SidAndAttributes[] Entries(string[] sids, List<byte[]> buffers, List<System.Runtime.InteropServices.GCHandle> pins)
    {
        Native.SidAndAttributes[] entries = new Native.SidAndAttributes[sids.Length];
        for (int i = 0; i < sids.Length; i++)
        {
            byte[] bytes = Binary(sids[i]);
            buffers.Add(bytes);
            System.Runtime.InteropServices.GCHandle pin = System.Runtime.InteropServices.GCHandle.Alloc(bytes, System.Runtime.InteropServices.GCHandleType.Pinned);
            pins.Add(pin);
            entries[i] = new Native.SidAndAttributes { Sid = pin.AddrOfPinnedObject() };
        }

        return entries;
    }
}
