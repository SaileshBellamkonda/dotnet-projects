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

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The token of a Windows network process.</summary>
/// <remarks>
/// <para>
/// The token is that of a service logon of <c>NT AUTHORITY\LocalService</c>, restricted with
/// <c>DISABLE_MAX_PRIVILEGE</c> (every privilege but that of passing through folders is deleted), of low integrity and
/// with no restricting SID, which would stop the process from starting. Its account has minimum local rights and
/// anonymous network credentials
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/services/localservice-account">LocalService</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/secauthz/restricted-tokens">restricted tokens</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/secauthz/mandatory-integrity-control">mandatory integrity
/// control</see>).
/// </para>
/// <para>
/// All network processes are the same account, so what one of them creates, its threads too, admits only the system: the
/// default list of the token grants SYSTEM and leaves the owner the right to read the list and nothing else
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/secauthz/well-known-sids">OWNER RIGHTS</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class SshWindowsToken
{
	/// <summary>Admits the system, and lets the owner of an object read its list and do nothing else.</summary>
	public const string SYSTEM_ONLY = "D:P(A;;GA;;;SY)(A;;RC;;;S-1-3-4)";

	private const string LOW_INTEGRITY = "S-1-16-4096";

	// The sub authority of the integrity levels up to low.
	private const int LOW_LEVEL = 0x1000;

	private const string TRAVERSE_PRIVILEGE = "SeChangeNotifyPrivilege";

	/// <summary>Makes the token of a new network process.</summary>
	/// <returns>A primary token.</returns>
	/// <exception cref="IOException">Thrown when the system refuses a step.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the token; a failed step disposes it.")]
	public static SafeAccessTokenHandle Create()
	{
		using SafeAccessTokenHandle service = Require(
			SshWindowsSeparationNative.LogonUser(
				"LocalService",
				"NT AUTHORITY",
				password: null,
				SshWindowsSeparationNative.LOGON32_LOGON_SERVICE,
				SshWindowsSeparationNative.LOGON32_PROVIDER_DEFAULT,
				out SafeAccessTokenHandle logon),
			logon,
			"LogonUserW(LocalService)");
		using SafeAccessTokenHandle primary = Require(
			SshWindowsSeparationNative.DuplicateToken(
				service,
				SshWindowsSeparationNative.TOKEN_ALL_ACCESS,
				attributes: 0,
				SshWindowsSeparationNative.SECURITY_IMPERSONATION,
				SshWindowsSeparationNative.TOKEN_PRIMARY,
				out SafeAccessTokenHandle duplicate),
			duplicate,
			"DuplicateTokenEx");
		SafeAccessTokenHandle token = Require(
			SshWindowsSeparationNative.CreateRestrictedToken(
				primary,
				SshWindowsSeparationNative.DISABLE_MAX_PRIVILEGE,
				0,
				0,
				0,
				0,
				0,
				0,
				out SafeAccessTokenHandle restricted),
			restricted,
			"CreateRestrictedToken");

		try
		{
			LowerIntegrity(token);
			LimitDefaults(token);

			return token;
		}
		catch
		{
			token.Dispose();

			throw;
		}
	}

	/// <summary>Says whether a token is what a network process is to run under.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns><see langword="true"/> when <see cref="Refusal"/> has nothing to say.</returns>
	public static bool IsNetworkToken(SafeAccessTokenHandle token) => Refusal(token) is null;

	/// <summary>Says why the token of this process is not what a network process is to run under.</summary>
	/// <returns>The reason, or <see langword="null"/> when it is such a token.</returns>
	/// <remarks>
	/// The token is read through the pseudo handle of
	/// <see href="https://learn.microsoft.com/en-us/windows/win32/api/processthreadsapi/nf-processthreadsapi-getcurrentprocesstoken">GetCurrentProcessToken</see>,
	/// which may only query. The token of a network process grants that process nothing, so it cannot open its own.
	/// </remarks>
	public static string? CurrentRefusal()
	{
		using SafeAccessTokenHandle token = new(SshWindowsSeparationNative.CURRENT_PROCESS_TOKEN);

		try
		{
			return Refusal(token);
		}
		finally
		{
			// The pseudo handle is not closed.
			token.SetHandleAsInvalid();
		}
	}

	/// <summary>Says why a token is not what a network process is to run under.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>
	/// <see langword="null"/> for a token of LocalService of at most low integrity that has no privilege but that of passing
	/// through folders and is no administrator; otherwise, in printable US-ASCII, the conditions that do not hold and what
	/// was read. A value that cannot be read does not hold.
	/// </returns>
	public static string? Refusal(SafeAccessTokenHandle token)
	{
		List<string> failed = [];

		SecurityIdentifier? user = UserOf(token);

		if (user is null || !user.IsWellKnown(WellKnownSidType.LocalServiceSid))
		{
			failed.Add("user");
		}

		IReadOnlyList<(SecurityIdentifier Sid, uint Attributes)> groups = GroupsOf(token);

		// Membership as CheckTokenMembership has it: an enabled group. A token always has groups.
		if (groups.Count == 0 || groups.Any(static group =>
			group.Sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid) && (group.Attributes & SshWindowsSeparationNative.SE_GROUP_ENABLED) != 0))
		{
			failed.Add("administrator");
		}

		int level = IntegrityOf(token);

		if (level is < 0 or > LOW_LEVEL)
		{
			failed.Add("integrity");
		}

		IReadOnlyList<(long Luid, uint Attributes)>? privileges = PrivilegesOf(token);

		if (privileges is null || privileges.Any(static privilege => privilege.Luid != SshWindowsSeparationNative.SE_CHANGE_NOTIFY_PRIVILEGE))
		{
			failed.Add("privileges");
		}

		return failed.Count == 0 ? null : $"Failed: {string.Join(", ", failed)}. {Describe(token)}";
	}

	/// <summary>Says what is read of a token that decides whether a network process may run under it.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>The user, groups, integrity and privileges with their state, in printable US-ASCII.</returns>
	public static string Describe(SafeAccessTokenHandle token)
	{
		SecurityIdentifier? user = UserOf(token);
		IReadOnlyList<(SecurityIdentifier Sid, uint Attributes)> groups = GroupsOf(token);
		int level = IntegrityOf(token);
		IReadOnlyList<(long Luid, uint Attributes)>? privileges = PrivilegesOf(token);
		string administrators = string.Join(' ', groups
			.Where(static group => group.Sid.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid))
			.Select(static group => string.Create(CultureInfo.InvariantCulture, $"0x{group.Attributes:X}")));

		return string.Create(
			CultureInfo.InvariantCulture,
			$"User {user?.Value ?? "unreadable"}; {groups.Count} groups, administrators {(administrators.Length == 0 ? "absent" : administrators)}; integrity {level}; privileges {(privileges is null ? "unreadable" : string.Join(", ", privileges.Select(NameOfPrivilege)))}.");
	}

	/// <summary>Gets the groups of a token, the logon session among them.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>Each group and its attributes; empty when they cannot be read.</returns>
	public static IReadOnlyList<(SecurityIdentifier Sid, uint Attributes)> GroupsOf(SafeAccessTokenHandle token)
	{
		byte[] buffer = Read(token, SshWindowsSeparationNative.TOKEN_GROUPS_CLASS);
		GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);

		try
		{
			// TOKEN_GROUPS: the count, then, aligned as a pointer is, pairs of the address of a SID and its attributes.
			int size = Marshal.SizeOf<SshWindowsSeparationNative.SidAndAttributes>();
			int count = buffer.Length < sizeof(uint) ? 0 : BinaryPrimitives.ReadInt32LittleEndian(buffer);
			List<(SecurityIdentifier, uint)> groups = new(count);

			for (int i = 0; i < count; i++)
			{
				SshWindowsSeparationNative.SidAndAttributes group =
					Marshal.PtrToStructure<SshWindowsSeparationNative.SidAndAttributes>(pin.AddrOfPinnedObject() + nint.Size + (i * size));
				groups.Add((new SecurityIdentifier(group.Sid), group.Attributes));
			}

			return groups;
		}
		finally
		{
			pin.Free();
		}
	}

	/// <summary>Enables privileges in the token of this process, which it has to hold already.</summary>
	/// <param name="names">The names of the privileges.</param>
	/// <exception cref="IOException">Thrown when the process does not hold one.</exception>
	public static void EnablePrivileges(params ReadOnlySpan<string> names)
	{
		using SafeAccessTokenHandle token = Require(
			SshWindowsSeparationNative.OpenProcessToken(
				SshWindowsSeparationNative.GetCurrentProcess(),
				SshWindowsSeparationNative.TOKEN_ADJUST_PRIVILEGES | SshWindowsSeparationNative.TOKEN_QUERY,
				out SafeAccessTokenHandle own),
			own,
			"OpenProcessToken");
		Span<byte> state = stackalloc byte[16];

		foreach (string name in names)
		{
			if (!SshWindowsSeparationNative.LookupPrivilegeValue(system: null, name, out long luid))
			{
				throw Failed($"LookupPrivilegeValueW({name})", Marshal.GetLastPInvokeError());
			}

			// TOKEN_PRIVILEGES with one entry: the count, the LUID and its attributes.
			BinaryPrimitives.WriteUInt32LittleEndian(state, 1);
			BinaryPrimitives.WriteInt64LittleEndian(state[4..], luid);
			BinaryPrimitives.WriteUInt32LittleEndian(state[12..], SshWindowsSeparationNative.SE_PRIVILEGE_ENABLED);
			bool adjusted = SshWindowsSeparationNative.AdjustTokenPrivileges(token, disableAll: false, state, state.Length, 0, 0);
			// The call succeeds and reports an error when the token does not hold the privilege.
			int error = Marshal.GetLastPInvokeError();

			if (!adjusted || error != 0)
			{
				throw Failed($"AdjustTokenPrivileges({name})", error);
			}
		}
	}

	private static void LowerIntegrity(SafeAccessTokenHandle token)
	{
		SecurityIdentifier level = new(LOW_INTEGRITY);
		byte[] sid = new byte[level.BinaryLength];
		level.GetBinaryForm(sid, 0);
		int size = Marshal.SizeOf<SshWindowsSeparationNative.SidAndAttributes>();
		nint label = Marshal.AllocHGlobal(size + sid.Length);

		try
		{
			// TOKEN_MANDATORY_LABEL, with the SID behind it.
			Marshal.Copy(sid, 0, label + size, sid.Length);
			Marshal.StructureToPtr(
				new SshWindowsSeparationNative.SidAndAttributes { Sid = label + size, Attributes = SshWindowsSeparationNative.SE_GROUP_INTEGRITY },
				label,
				fDeleteOld: false);
			Set(token, SshWindowsSeparationNative.TOKEN_INTEGRITY_LEVEL_CLASS, label, size + sid.Length);
		}
		finally
		{
			Marshal.FreeHGlobal(label);
		}
	}

	// The owner of what the process makes is its account, and the list is the one above.
	private static void LimitDefaults(SafeAccessTokenHandle token)
	{
		RawAcl list = new RawSecurityDescriptor(SYSTEM_ONLY).DiscretionaryAcl!;
		byte[] bytes = new byte[list.BinaryLength];
		list.GetBinaryForm(bytes, 0);
		SecurityIdentifier service = new(WellKnownSidType.LocalServiceSid, domainSid: null);
		byte[] owner = new byte[service.BinaryLength];
		service.GetBinaryForm(owner, 0);
		nint memory = Marshal.AllocHGlobal(nint.Size + Math.Max(bytes.Length, owner.Length));

		try
		{
			Marshal.Copy(bytes, 0, memory + nint.Size, bytes.Length);
			Marshal.WriteIntPtr(memory, memory + nint.Size);
			Set(token, SshWindowsSeparationNative.TOKEN_DEFAULT_DACL_CLASS, memory, nint.Size);
			Marshal.Copy(owner, 0, memory + nint.Size, owner.Length);
			Set(token, SshWindowsSeparationNative.TOKEN_OWNER_CLASS, memory, nint.Size);
		}
		finally
		{
			Marshal.FreeHGlobal(memory);
		}
	}

	private static void Set(SafeAccessTokenHandle token, int informationClass, nint information, int length)
	{
		if (!SshWindowsSeparationNative.SetTokenInformation(token, informationClass, information, (uint)length))
		{
			throw Failed(
				string.Create(CultureInfo.InvariantCulture, $"SetTokenInformation({informationClass})"), Marshal.GetLastPInvokeError());
		}
	}

	// Gives the last sub authority of the label, or -1 when it cannot be read.
	private static int IntegrityOf(SafeAccessTokenHandle token)
	{
		byte[] buffer = Read(token, SshWindowsSeparationNative.TOKEN_INTEGRITY_LEVEL_CLASS);

		if (buffer.Length == 0)
		{
			return -1;
		}

		GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);

		try
		{
			SecurityIdentifier level = new(Marshal.ReadIntPtr(pin.AddrOfPinnedObject()));
			string text = level.Value;

			return int.TryParse(text.AsSpan(text.LastIndexOf('-') + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int value) ? value : -1;
		}
		finally
		{
			pin.Free();
		}
	}

	private static SecurityIdentifier? UserOf(SafeAccessTokenHandle token)
	{
		byte[] buffer = Read(token, SshWindowsSeparationNative.TOKEN_USER_CLASS);

		if (buffer.Length == 0)
		{
			return null;
		}

		GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);

		try
		{
			// TOKEN_USER starts with the address of the SID.
			return new SecurityIdentifier(Marshal.ReadIntPtr(pin.AddrOfPinnedObject()));
		}
		finally
		{
			pin.Free();
		}
	}

	private static List<(long Luid, uint Attributes)>? PrivilegesOf(SafeAccessTokenHandle token)
	{
		byte[] buffer = Read(token, SshWindowsSeparationNative.TOKEN_PRIVILEGES_CLASS);

		if (buffer.Length < sizeof(uint))
		{
			return null;
		}

		// TOKEN_PRIVILEGES: the count, then entries of 12 bytes that start with the LUID.
		int count = BinaryPrimitives.ReadInt32LittleEndian(buffer);
		List<(long, uint)> privileges = new(count);

		for (int i = 0; i < count; i++)
		{
			ReadOnlySpan<byte> entry = buffer.AsSpan(4 + (i * 12), 12);
			privileges.Add((BinaryPrimitives.ReadInt64LittleEndian(entry), BinaryPrimitives.ReadUInt32LittleEndian(entry[8..])));
		}

		return privileges;
	}

	// The name where the system gives one, the number and the attributes. A network process cannot ask for names, so the one
	// privilege it may have is named here.
	private static string NameOfPrivilege((long Luid, uint Attributes) privilege)
	{
		Span<char> buffer = stackalloc char[64];
		int length = buffer.Length;
		long luid = privilege.Luid;
		string name = luid == SshWindowsSeparationNative.SE_CHANGE_NOTIFY_PRIVILEGE
			? TRAVERSE_PRIVILEGE
			: SshWindowsSeparationNative.LookupPrivilegeName(system: null, in luid, ref MemoryMarshal.GetReference(buffer), ref length)
				? new string(buffer[..length])
				: "unnamed";

		return string.Create(CultureInfo.InvariantCulture, $"{name} ({luid}, 0x{privilege.Attributes:X})");
	}

	private static byte[] Read(SafeAccessTokenHandle token, int informationClass)
	{
		_ = SshWindowsSeparationNative.GetTokenInformation(token, informationClass, [], 0, out int needed);
		byte[] buffer = new byte[Math.Max(needed, 0)];

		return needed > 0 && SshWindowsSeparationNative.GetTokenInformation(token, informationClass, buffer, buffer.Length, out _) ? buffer : [];
	}

	private static SafeAccessTokenHandle Require(bool succeeded, SafeAccessTokenHandle token, string what)
	{
		if (succeeded)
		{
			return token;
		}

		int error = Marshal.GetLastPInvokeError();
		token.Dispose();

		throw Failed(what, error);
	}

	// The system's error number is the HResult.
	private static IOException Failed(string call, int error) =>
		new(string.Create(CultureInfo.InvariantCulture, $"{call} failed with error {error}: {Marshal.GetPInvokeErrorMessage(error)}"), error);
}
