// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using Microsoft.Win32.SafeHandles;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The token of a login.</summary>
/// <param name="Token">A primary token of the account, limited for an administrator.</param>
/// <param name="IsAdministrator">Whether the account is a member of the local administrators.</param>
internal sealed record SshWindowsLogon(SafeAccessTokenHandle Token, bool IsAdministrator) : IDisposable
{
	public void Dispose() => Token.Dispose();
}

/// <summary>Obtains the tokens of logins: by password, without one, and from a GSSAPI identity.</summary>
/// <remarks>
/// <para>
/// A password logon is of the network kind with the clear text, so that the token reaches the network as the user. A logon
/// without a password is a service-for-user logon, which reaches no network share. Every token is checked to be of the
/// account asked for, by its security identifier, and to be of a level that can act for it. A token of a member of the
/// local administrators is restricted with <c>LUA_TOKEN</c> and <c>DISABLE_MAX_PRIVILEGE</c>, given medium integrity and
/// made the owner of what it creates
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/secauthz/restricted-tokens">restricted tokens</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsTokens
{
	private const string MSV1_0 = "MICROSOFT_AUTHENTICATION_PACKAGE_V1_0";
	private const string NEGOTIATE = "Negotiate";
	private const string MEDIUM_INTEGRITY = "S-1-16-8192";
	private const int MEDIUM_LEVEL = 0x2000;

	/// <summary>Enables the privilege of acting as part of the system, which a logon without a password needs.</summary>
	/// <exception cref="IOException">Thrown when the process does not hold it.</exception>
	public static void EnableTrustedComputingBase() => EnablePrivilege("SeTcbPrivilege");

	/// <summary>Enables a privilege the token of this process holds.</summary>
	/// <param name="name">The name of the privilege.</param>
	/// <exception cref="IOException">Thrown when the process does not hold it.</exception>
	public static void EnablePrivilege(string name)
	{
		if (!OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out SafeAccessTokenHandle own))
		{
			throw Failed("OpenProcessToken", Marshal.GetLastPInvokeError());
		}

		using (own)
		{
			if (!LookupPrivilegeValue(system: null, name, out long luid))
			{
				throw Failed($"LookupPrivilegeValue({name})", Marshal.GetLastPInvokeError());
			}

			// TOKEN_PRIVILEGES with one entry: the count, the LUID and its attributes.
			Span<byte> state = stackalloc byte[16];
			BinaryPrimitives.WriteUInt32LittleEndian(state, 1);
			BinaryPrimitives.WriteInt64LittleEndian(state[4..], luid);
			BinaryPrimitives.WriteUInt32LittleEndian(state[12..], SE_PRIVILEGE_ENABLED);
			bool adjusted = AdjustTokenPrivileges(own, disableAll: false, state, state.Length, 0, 0);
			// The call succeeds and reports an error when the token does not hold the privilege.
			int error = Marshal.GetLastPInvokeError();

			if (!adjusted || error != 0)
			{
				throw Failed($"AdjustTokenPrivileges({name})", error);
			}
		}
	}

	/// <summary>Logs an account on with its password.</summary>
	/// <param name="account">The account, as <see cref="SshWindowsAccountProvider"/> found it.</param>
	/// <param name="password">The password.</param>
	/// <returns>The logon.</returns>
	/// <exception cref="IOException">
	/// Thrown when the system refuses; its <see cref="Exception.HResult"/> is the Win32 error.
	/// </exception>
	public static SshWindowsLogon LogOnWithPassword(SshAccount account, ReadOnlySpan<char> password)
	{
		ArgumentNullException.ThrowIfNull(account);
		(string user, string? domain) = Split(account.Name);
		// Pinned, so that the only copy of the password can be erased.
		char[] text = GC.AllocateArray<char>(password.Length + 1, pinned: true);

		try
		{
			password.CopyTo(text);

			if (!LogonUser(
				user,
				domain ?? ".",
				Marshal.UnsafeAddrOfPinnedArrayElement(text, 0),
				LOGON32_LOGON_NETWORK_CLEARTEXT,
				provider: 0,
				out SafeAccessTokenHandle token,
				0,
				0,
				0,
				0))
			{
				int error = Marshal.GetLastPInvokeError();
				token.Dispose();

				throw Failed("LogonUserEx", error);
			}

			using (token)
			{
				return Take(token, account);
			}
		}
		finally
		{
			text.AsSpan().Clear();
		}
	}

	/// <summary>Logs an account on without a password (service for user), which needs the TCB privilege.</summary>
	/// <param name="account">The account, as <see cref="SshWindowsAccountProvider"/> found it.</param>
	/// <returns>The logon.</returns>
	/// <exception cref="IOException">Thrown when the system refuses.</exception>
	public static SshWindowsLogon LogOnWithoutPassword(SshAccount account)
	{
		ArgumentNullException.ThrowIfNull(account);
		EnableTrustedComputingBase();
		(string user, string? domain) = Split(account.Name);

		using SafeAccessTokenHandle token = ServiceForUser(
			user, domain ?? Environment.MachineName, domain is null ? MSV1_0 : NEGOTIATE);

		return Take(token, account);
	}

	/// <summary>Takes the token of an identity a GSSAPI exchange established.</summary>
	/// <param name="account">The account the user asked for.</param>
	/// <param name="identity">The identity of the client.</param>
	/// <returns>The logon.</returns>
	/// <exception cref="IOException">Thrown when the identity is of another account or cannot act for it.</exception>
	public static SshWindowsLogon FromIdentity(SshAccount account, WindowsIdentity identity)
	{
		ArgumentNullException.ThrowIfNull(account);
		ArgumentNullException.ThrowIfNull(identity);

		return Take(identity.AccessToken, account);
	}

	/// <summary>Gets the groups of a token, those for denying only included.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>Each group and its attributes.</returns>
	/// <exception cref="IOException">Thrown when the token cannot be read.</exception>
	public static List<(SecurityIdentifier Sid, uint Attributes)> GroupsOf(SafeAccessTokenHandle token) =>
		Read(token, TOKEN_GROUPS_CLASS, static (buffer, _) =>
		{
			// TOKEN_GROUPS: the count, then, aligned as a pointer is, pairs of the address of a SID and its attributes.
			int count = Marshal.ReadInt32(buffer);
			int size = Marshal.SizeOf<SidAndAttributes>();
			List<(SecurityIdentifier, uint)> groups = new(count);

			for (int i = 0; i < count; i++)
			{
				SidAndAttributes group = Marshal.PtrToStructure<SidAndAttributes>(buffer + nint.Size + (i * size));
				groups.Add((new SecurityIdentifier(group.Sid), group.Attributes));
			}

			return groups;
		});

	/// <summary>Gets the privileges of a token.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>The LUIDs.</returns>
	/// <exception cref="IOException">Thrown when the token cannot be read.</exception>
	public static List<long> PrivilegesOf(SafeAccessTokenHandle token) =>
		Read(token, TOKEN_PRIVILEGES_CLASS, static (buffer, _) =>
		{
			// TOKEN_PRIVILEGES: the count, then entries of 12 bytes that start with the LUID.
			int count = Marshal.ReadInt32(buffer);

			return Enumerable.Range(0, count).Select(i => Marshal.ReadInt64(buffer, 4 + (i * 12))).ToList();
		});

	/// <summary>Gets the integrity level of a token.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>The last sub authority of its label.</returns>
	/// <exception cref="IOException">Thrown when the token cannot be read.</exception>
	public static int IntegrityOf(SafeAccessTokenHandle token) =>
		Read(token, TOKEN_INTEGRITY_LEVEL_CLASS, static (buffer, _) =>
		{
			string level = new SecurityIdentifier(Marshal.ReadIntPtr(buffer)).Value;

			return int.Parse(level.AsSpan(level.LastIndexOf('-') + 1), NumberStyles.None, CultureInfo.InvariantCulture);
		});

	// The token the caller keeps: a primary copy of the given one, of the account and limited for an administrator.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The token is returned; a failure disposes it.")]
	private static SshWindowsLogon Take(SafeAccessTokenHandle source, SshAccount account)
	{
		DemandLevel(source);

		if (!DuplicateToken(source, TOKEN_ALL_ACCESS, 0, SECURITY_IMPERSONATION, TOKEN_PRIMARY, out SafeAccessTokenHandle primary))
		{
			int error = Marshal.GetLastPInvokeError();
			primary.Dispose();

			throw Failed("DuplicateTokenEx", error);
		}

		try
		{
			SecurityIdentifier user = UserOf(primary);

			if (user.Value != account.Id)
			{
				throw new IOException($"The token is of {user.Value} and not of the account {account.Id}.");
			}

			// Present in any state: a member whose group is for denying only is a member still.
			bool administrator = GroupsOf(primary).Any(static group => group.Sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
				|| account.Id.EndsWith("-500", StringComparison.Ordinal);

			if (!administrator)
			{
				return new SshWindowsLogon(primary, IsAdministrator: false);
			}

			SafeAccessTokenHandle limited = Limit(primary, user);
			primary.Dispose();

			return new SshWindowsLogon(limited, IsAdministrator: true);
		}
		catch
		{
			primary.Dispose();

			throw;
		}
	}

	// An identification token names a user and may not act as that user: it is what a logon without the privilege gives.
	private static void DemandLevel(SafeAccessTokenHandle token)
	{
		int type = Read(token, TOKEN_TYPE_CLASS, static (buffer, _) => Marshal.ReadInt32(buffer));

		if (type != TOKEN_IMPERSONATION)
		{
			return;
		}

		int level = Read(token, TOKEN_IMPERSONATION_LEVEL_CLASS, static (buffer, _) => Marshal.ReadInt32(buffer));

		if (level < SECURITY_IMPERSONATION)
		{
			throw new IOException($"The token has impersonation level {level}, which cannot act for the account.");
		}
	}

	private static SafeAccessTokenHandle Limit(SafeAccessTokenHandle primary, SecurityIdentifier user)
	{
		if (!CreateRestrictedToken(primary, LUA_TOKEN | DISABLE_MAX_PRIVILEGE, 0, 0, 0, 0, 0, 0, out SafeAccessTokenHandle limited))
		{
			int error = Marshal.GetLastPInvokeError();
			limited.Dispose();

			throw Failed("CreateRestrictedToken", error);
		}

		try
		{
			if (IntegrityOf(limited) > MEDIUM_LEVEL)
			{
				SetIntegrity(limited);
			}

			// The list of an elevated token names the administrators, which this one may only deny: what the user's
			// processes make would be closed to them.
			RawAcl list = new RawSecurityDescriptor($"D:(A;;GA;;;{user.Value})(A;;GA;;;SY)").DiscretionaryAcl!;
			byte[] acl = new byte[list.BinaryLength];
			list.GetBinaryForm(acl, 0);
			byte[] owner = new byte[user.BinaryLength];
			user.GetBinaryForm(owner, 0);
			SetPointed(limited, TOKEN_OWNER_CLASS, owner, "SetTokenInformation(TokenOwner)");
			SetPointed(limited, TOKEN_DEFAULT_DACL_CLASS, acl, "SetTokenInformation(TokenDefaultDacl)");

			if (GroupsOf(limited).Any(static group =>
					group.Sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) && (group.Attributes & SE_GROUP_ENABLED) != 0)
				|| PrivilegesOf(limited).Any(static luid => luid != SE_CHANGE_NOTIFY_PRIVILEGE)
				|| IntegrityOf(limited) > MEDIUM_LEVEL)
			{
				throw new IOException("The restricted token of the administrator is not limited.");
			}

			return limited;
		}
		catch
		{
			limited.Dispose();

			throw;
		}
	}

	private static void SetIntegrity(SafeAccessTokenHandle token)
	{
		SecurityIdentifier level = new(MEDIUM_INTEGRITY);
		byte[] sid = new byte[level.BinaryLength];
		level.GetBinaryForm(sid, 0);
		int size = Marshal.SizeOf<SidAndAttributes>();
		nint label = Marshal.AllocHGlobal(size + sid.Length);

		try
		{
			// TOKEN_MANDATORY_LABEL, with the SID behind it.
			Marshal.Copy(sid, 0, label + size, sid.Length);
			Marshal.StructureToPtr(new SidAndAttributes { Sid = label + size, Attributes = SE_GROUP_INTEGRITY }, label, fDeleteOld: false);

			if (!SetTokenInformation(token, TOKEN_INTEGRITY_LEVEL_CLASS, label, (uint)(size + sid.Length)))
			{
				throw Failed("SetTokenInformation(TokenIntegrityLevel)", Marshal.GetLastPInvokeError());
			}
		}
		finally
		{
			Marshal.FreeHGlobal(label);
		}
	}

	// TOKEN_OWNER and TOKEN_DEFAULT_DACL are one pointer, here to the bytes behind it.
	private static void SetPointed(SafeAccessTokenHandle token, int informationClass, byte[] value, string call)
	{
		nint memory = Marshal.AllocHGlobal(nint.Size + value.Length);

		try
		{
			Marshal.Copy(value, 0, memory + nint.Size, value.Length);
			Marshal.WriteIntPtr(memory, memory + nint.Size);

			if (!SetTokenInformation(token, informationClass, memory, (uint)nint.Size))
			{
				throw Failed(call, Marshal.GetLastPInvokeError());
			}
		}
		finally
		{
			Marshal.FreeHGlobal(memory);
		}
	}

	private static SecurityIdentifier UserOf(SafeAccessTokenHandle token) =>
		// TOKEN_USER starts with the address of the SID.
		Read(token, TOKEN_USER_CLASS, static (buffer, _) => new SecurityIdentifier(Marshal.ReadIntPtr(buffer)));

	private static T Read<T>(SafeAccessTokenHandle token, int informationClass, Func<nint, int, T> read)
	{
		_ = GetTokenInformation(token, informationClass, 0, 0, out int needed);
		int error = Marshal.GetLastPInvokeError();

		if (needed <= 0)
		{
			throw Failed(string.Create(CultureInfo.InvariantCulture, $"GetTokenInformation({informationClass})"), error);
		}

		nint buffer = Marshal.AllocHGlobal(needed);

		try
		{
			return GetTokenInformation(token, informationClass, buffer, needed, out _)
				? read(buffer, needed)
				: throw Failed(
					string.Create(CultureInfo.InvariantCulture, $"GetTokenInformation({informationClass})"), Marshal.GetLastPInvokeError());
		}
		finally
		{
			Marshal.FreeHGlobal(buffer);
		}
	}

	// DOMAIN\name of a domain account, or the bare name of one of this computer.
	private static (string User, string? Domain) Split(string name)
	{
		int separator = name.IndexOf('\\', StringComparison.Ordinal);

		return separator < 0 ? (name, null) : (name[(separator + 1)..], name[..separator]);
	}

	// LsaLogonUser with MSV1_0_S4U_LOGON for an account of this computer and KERB_S4U_LOGON for one of a domain.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The token is returned; a failure disposes it.")]
	private static SafeAccessTokenHandle ServiceForUser(string user, string domain, string package)
	{
		int status = LsaConnect(out nint lsa);

		if (status != 0)
		{
			throw Refused("LsaConnectUntrusted", status, subStatus: 0);
		}

		nint packageName = Marshal.StringToHGlobalAnsi(package);
		nint originName = Marshal.StringToHGlobalAnsi("goldbull-ssh");
		int head = Marshal.SizeOf<ServiceForUserLogon>();
		int length = head + ((user.Length + domain.Length) * sizeof(char));
		nint information = Marshal.AllocHGlobal(length);

		try
		{
			CountedString wanted = Counted(packageName, package.Length);
			status = LsaLookupPackage(lsa, in wanted, out uint id);

			if (status != 0)
			{
				throw Refused("LsaLookupAuthenticationPackage", status, subStatus: 0);
			}

			nint userText = information + head;
			nint domainText = userText + (user.Length * sizeof(char));
			Marshal.Copy(user.ToCharArray(), 0, userText, user.Length);
			Marshal.Copy(domain.ToCharArray(), 0, domainText, domain.Length);
			Marshal.StructureToPtr(
				new ServiceForUserLogon
				{
					MessageType = S4U_LOGON_MESSAGE,
					User = Counted(userText, user.Length * sizeof(char)),
					Domain = Counted(domainText, domain.Length * sizeof(char)),
				},
				information,
				fDeleteOld: false);
			CountedString origin = Counted(originName, "goldbull-ssh".Length);
			TokenSource source = new() { Name = BinaryPrimitives.ReadInt64LittleEndian("gbssh\0\0\0"u8) };

			status = LsaLogonUser(
				lsa, in origin, SECURITY_LOGON_NETWORK, id, information, (uint)length, 0, in source,
				out nint profile, out _, out _, out SafeAccessTokenHandle token, out _, out int subStatus);

			if (profile != 0)
			{
				_ = LsaFree(profile);
			}

			if (status != 0)
			{
				token.Dispose();

				throw Refused("LsaLogonUser", status, subStatus);
			}

			return token;
		}
		finally
		{
			Marshal.FreeHGlobal(information);
			Marshal.FreeHGlobal(originName);
			Marshal.FreeHGlobal(packageName);
			_ = LsaClose(lsa);
		}
	}

	private static CountedString Counted(nint text, int bytes) =>
		new() { Length = (ushort)bytes, MaximumLength = (ushort)bytes, Buffer = text };

	private static IOException Refused(string call, int status, int subStatus)
	{
		int error = ErrorOfStatus(status);

		return new IOException(
			string.Create(CultureInfo.InvariantCulture, $"{call} failed with status 0x{status:X8}, substatus 0x{subStatus:X8}, error {error}."),
			error);
	}
}
