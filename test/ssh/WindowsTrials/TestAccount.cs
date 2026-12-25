using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;

namespace WindowsTrials;

/// <summary>A local account that exists only for one trial. Its password is random and is never printed or stored.</summary>
internal sealed unsafe class TestAccount : IDisposable
{
    private const uint NormalAccount = 0x0200;
    private const uint Script = 0x0001;
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnpqrstuvwxyz23456789";

    private TestAccount(string name, string password)
    {
        Name = name;
        Password = password;
    }

    /// <summary>Gets the account name.</summary>
    public string Name { get; }

    /// <summary>Gets the password. Never print it.</summary>
    public string Password { get; }

    /// <summary>Gets the account SID.</summary>
    public SecurityIdentifier Sid => (SecurityIdentifier)new NTAccount(Environment.MachineName, Name).Translate(typeof(SecurityIdentifier));

    /// <summary>Creates an account that is a member of Users, and of Administrators on request.</summary>
    public static TestAccount Create(bool administrator = false)
    {
        string name = "gbt" + Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant();
        string password = RandomNumberGenerator.GetString(Alphabet, 24) + "aZ9!";
        fixed (char* namePointer = name)
        fixed (char* passwordPointer = password)
        {
            Native.UserInfo1 info = new()
            {
                Name = (nint)namePointer,
                Password = (nint)passwordPointer,
                Privilege = 1,
                Flags = Script | NormalAccount,
            };
            int status = Native.NetUserAdd(null, 1, &info, out uint parameter);
            if (status != 0)
            {
                throw new InvalidOperationException($"NetUserAdd: {Log.Error(status)} parameter={parameter}");
            }
        }

        TestAccount account = new(name, password);
        account.AddToGroup(WellKnownSidType.BuiltinUsersSid);
        if (administrator)
        {
            account.AddToGroup(WellKnownSidType.BuiltinAdministratorsSid);
        }

        return account;
    }

    /// <summary>Logs the account on with its password.</summary>
    public SafeAccessTokenHandle? Logon(int logonType, out int error)
    {
        bool succeeded = Native.LogonUserW(Name, ".", Password, logonType, 0, out SafeAccessTokenHandle token);
        error = succeeded ? 0 : Marshal.GetLastPInvokeError();
        if (succeeded)
        {
            return token;
        }

        token.Dispose();
        return null;
    }

    /// <summary>Removes the profile, when one was made, and the account.</summary>
    public void Dispose()
    {
        try
        {
            string sid = Sid.Value;
            if (!Native.DeleteProfileW(sid, null, null))
            {
                Log.Line($"  cleanup DeleteProfileW: {Log.LastError()} (expected when no profile was made)");
            }
        }
        finally
        {
            int status = Native.NetUserDel(null, Name);
            string outcome = status == 0 ? "ok" : Log.Error(status);
            Log.Line($"  cleanup NetUserDel {Name}: {outcome}");
        }
    }

    private void AddToGroup(WellKnownSidType type)
    {
        // The group name is localized, so it is looked up from the SID.
        SecurityIdentifier group = new(type, null);
        string groupName = ((NTAccount)group.Translate(typeof(NTAccount))).Value;
        groupName = groupName[(groupName.IndexOf('\\', StringComparison.Ordinal) + 1)..];
        fixed (char* member = $"{Environment.MachineName}\\{Name}")
        {
            // LOCALGROUP_MEMBERS_INFO_3 is one string pointer.
            nint entry = (nint)member;
            int status = Native.NetLocalGroupAddMembers(null, groupName, 3, &entry, 1);
            if (status != 0)
            {
                Log.Line($"  NetLocalGroupAddMembers {groupName}: {Log.Error(status)}");
            }
        }
    }
}
