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
/// All network processes are the same account, so what one of them creates, its threads too, admits neither the account
/// nor the owner: the default list of the token grants SYSTEM and the logon session of this token, which the process
/// needs to open what it made itself, and leaves the owner the right to read the list and nothing else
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
			"log on the service account");
		using SafeAccessTokenHandle primary = Require(
			SshWindowsSeparationNative.DuplicateToken(
				service,
				SshWindowsSeparationNative.TOKEN_ALL_ACCESS,
				attributes: 0,
				SshWindowsSeparationNative.SECURITY_IMPERSONATION,
				SshWindowsSeparationNative.TOKEN_PRIMARY,
				out SafeAccessTokenHandle duplicate),
			duplicate,
			"copy the token of the service account");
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
			"restrict the token");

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
	/// <returns>
	/// <see langword="true"/> for a token of LocalService of at most low integrity that has no privilege but that of passing
	/// through folders and is no administrator.
	/// </returns>
	public static bool IsNetworkToken(SafeAccessTokenHandle token)
	{
		using WindowsIdentity identity = new(token.DangerousGetHandle());

		if (identity.User is not { } user || !user.IsWellKnown(WellKnownSidType.LocalServiceSid)
			|| new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator))
		{
			return false;
		}

		return IntegrityOf(token) is <= LOW_LEVEL and >= 0 && HasOnlyTraverse(token);
	}

	/// <summary>Says whether the token of this process is what a network process is to run under.</summary>
	/// <returns><see langword="true"/> when it is.</returns>
	public static bool IsCurrentNetworkToken()
	{
		if (!SshWindowsSeparationNative.OpenProcessToken(
			SshWindowsSeparationNative.GetCurrentProcess(), SshWindowsSeparationNative.TOKEN_QUERY | 0x0002, out SafeAccessTokenHandle token))
		{
			token.Dispose();

			return false;
		}

		using (token)
		{
			return IsNetworkToken(token);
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
			"open the token of the server");
		Span<byte> state = stackalloc byte[16];

		foreach (string name in names)
		{
			if (!SshWindowsSeparationNative.LookupPrivilegeValue(system: null, name, out long luid))
			{
				throw Failed("find a privilege", Marshal.GetLastPInvokeError());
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
				throw Failed("enable a privilege", error);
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

	// The owner of what the process makes is its account; the list admits the system and this logon alone.
	private static void LimitDefaults(SafeAccessTokenHandle token)
	{
		RawAcl list = new RawSecurityDescriptor(SYSTEM_ONLY + "(A;;GA;;;" + LogonSessionOf(token) + ")").DiscretionaryAcl!;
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
			throw Failed("set up the token", Marshal.GetLastPInvokeError());
		}
	}

	// The SID of the logon session, which each logon of a service account gets anew; no member of WindowsIdentity gives it.
	private static string LogonSessionOf(SafeAccessTokenHandle token)
	{
		byte[] buffer = Read(token, SshWindowsSeparationNative.TOKEN_GROUPS_CLASS);
		GCHandle pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);

		try
		{
			// TOKEN_GROUPS: the count, then, aligned as a pointer is, pairs of the address of a SID and its attributes.
			int size = Marshal.SizeOf<SshWindowsSeparationNative.SidAndAttributes>();
			int count = buffer.Length < sizeof(uint) ? 0 : BinaryPrimitives.ReadInt32LittleEndian(buffer);

			for (int i = 0; i < count; i++)
			{
				SshWindowsSeparationNative.SidAndAttributes group =
					Marshal.PtrToStructure<SshWindowsSeparationNative.SidAndAttributes>(pin.AddrOfPinnedObject() + nint.Size + (i * size));

				if ((group.Attributes & SshWindowsSeparationNative.SE_GROUP_LOGON_ID) == SshWindowsSeparationNative.SE_GROUP_LOGON_ID)
				{
					return new SecurityIdentifier(group.Sid).Value;
				}
			}

			throw new IOException("The token of the service account has no logon session SID.");
		}
		finally
		{
			pin.Free();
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

	private static bool HasOnlyTraverse(SafeAccessTokenHandle token)
	{
		byte[] buffer = Read(token, SshWindowsSeparationNative.TOKEN_PRIVILEGES_CLASS);

		if (buffer.Length < sizeof(uint) || !SshWindowsSeparationNative.LookupPrivilegeValue(system: null, TRAVERSE_PRIVILEGE, out long traverse))
		{
			return false;
		}

		// TOKEN_PRIVILEGES: the count, then entries of 12 bytes that start with the LUID.
		uint count = BinaryPrimitives.ReadUInt32LittleEndian(buffer);

		for (int i = 0; i < count; i++)
		{
			if (BinaryPrimitives.ReadInt64LittleEndian(buffer.AsSpan(4 + (i * 12))) != traverse)
			{
				return false;
			}
		}

		return true;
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
	private static IOException Failed(string what, int error) =>
		new(string.Create(CultureInfo.InvariantCulture, $"Could not {what}: {Marshal.GetPInvokeErrorMessage(error)}."), error);
}
