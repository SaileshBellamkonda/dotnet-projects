// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Server.Hosting;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>Says whether a user name stands for an administrator of this computer.</summary>
/// <remarks>
/// <para>
/// On Linux it is <c>root</c>, in any letter case, and every account with the user identifier 0. On Windows it is
/// <c>Administrator</c>, with or without a domain, the built-in administrator under any name, the system account and
/// every member of the local Administrators group, directly or through another group.
/// </para>
/// <para>
/// A name the computer has no account for is no administrator. A name it cannot answer about counts as one.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static partial class SshAdministratorAccounts
{
	// errno values of the header asm-generic/errno-base.h, as getpwnam(3) gives them: no entry, no such process, and a
	// buffer that is too small.
	private const int NO_ENTRY = 2;
	private const int NO_PROCESS = 3;
	private const int TOO_SMALL = 34;
	private const int LARGEST_ENTRY = 1 << 20;

	// A Win32 value: groups held through other groups count.
	private const int INCLUDE_INDIRECT = 1;

	public static bool IsAdministrator(string userName, ILogger logger)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(logger);

		// The system would read such a name only up to the zero.
		if (userName.Contains('\0', StringComparison.Ordinal))
		{
			return true;
		}

		if (userName.Length == 0)
		{
			return false;
		}

		return OperatingSystem.IsWindows() ? IsWindowsAdministrator(userName, logger) : IsSuperUser(userName, FindUserId, logger);
	}

	/// <summary>Gets the user identifier of an account, or <see langword="null"/> when there is no such account.</summary>
	/// <exception cref="IOException">Thrown when the system cannot say.</exception>
	[UnsupportedOSPlatform("windows")]
	public static uint? FindUserId(string userName)
	{
		// struct passwd of the header pwd.h starts with the name and the password, two pointers, and then the identifier.
		byte[] entry = new byte[256];

		for (int size = 1024; size <= LARGEST_ENTRY; size *= 4)
		{
			byte[] text = new byte[size];
			int error = GetPasswordEntry(userName, entry, text, (nuint)text.Length, out nint found);

			if (error == TOO_SMALL)
			{
				continue;
			}

			if (found != 0)
			{
				return BinaryPrimitives.ReadUInt32LittleEndian(entry.AsSpan(2 * nint.Size));
			}

			return error is 0 or NO_ENTRY or NO_PROCESS
				? null
				: throw new IOException($"The account could not be looked up (error {error}).", error);
		}

		throw new IOException("The entry of the account is too large.", TOO_SMALL);
	}

	/// <summary>The rule of Linux, with the lookup of user identifiers handed in.</summary>
	public static bool IsSuperUser(string userName, Func<string, uint?> findUserId, ILogger logger)
	{
		if (userName.Trim().Equals("root", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		try
		{
			return findUserId(userName) == 0;
		}
		catch (IOException exception)
		{
			SshServerLog.AccountLookupFailed(logger, exception.HResult);

			return true;
		}
	}

	[SupportedOSPlatform("windows")]
	private static bool IsWindowsAdministrator(string userName, ILogger logger)
	{
		string simple = userName[(userName.LastIndexOf('\\') + 1)..].Split('@')[0].Trim(' ', '.');

		if (simple.Equals("Administrator", StringComparison.OrdinalIgnoreCase))
		{
			return true;
		}

		// "." stands for this computer where one signs in, and not where an account is looked up.
		string name = userName.StartsWith(@".\", StringComparison.Ordinal) ? Environment.MachineName + userName[1..] : userName;

		try
		{
			SecurityIdentifier identifier = (SecurityIdentifier)new NTAccount(name).Translate(typeof(SecurityIdentifier));

			return identifier.IsWellKnown(WellKnownSidType.LocalSystemSid)
				|| identifier.IsWellKnown(WellKnownSidType.BuiltinAdministratorsSid)
				|| (identifier.IsAccountSid() && identifier.Value.EndsWith("-500", StringComparison.Ordinal))
				|| IsInAdministrators(identifier.Translate(typeof(NTAccount)).Value, logger);
		}
		catch (IdentityNotMappedException)
		{
			return false;
		}
		catch (Exception exception) when (exception is SystemException or ArgumentException)
		{
			SshServerLog.AccountLookupFailed(logger, exception.HResult);

			return true;
		}
	}

	[SupportedOSPlatform("windows")]
	private static bool IsInAdministrators(string account, ILogger logger)
	{
		// The name of the group depends on the language of the system.
		string administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null).Translate(typeof(NTAccount)).Value;
		administrators = administrators[(administrators.LastIndexOf('\\') + 1)..];

		int error = GetUserLocalGroups(null, account, 0, INCLUDE_INDIRECT, out nint groups, -1, out int count, out _);

		try
		{
			// Each element is a structure of one pointer to a name.
			return IsAmongAdministrators(
				error,
				Enumerable.Range(0, error == 0 ? count : 0).Select(i => Marshal.PtrToStringUni(Marshal.ReadIntPtr(groups, i * nint.Size))),
				administrators,
				logger);
		}
		finally
		{
			if (groups != 0)
			{
				_ = FreeBuffer(groups);
			}
		}
	}

	/// <summary>What the system's answer about the groups of an account comes to.</summary>
	/// <remarks>
	/// The account exists, as its name has mapped to it: a system that then does not know it as a user, or says nothing
	/// else, has not said that it is no administrator.
	/// </remarks>
	public static bool IsAmongAdministrators(int error, IEnumerable<string?> groups, string administrators, ILogger logger)
	{
		if (error != 0)
		{
			SshServerLog.AccountLookupFailed(logger, error);

			return true;
		}

		return groups.Contains(administrators, StringComparer.OrdinalIgnoreCase);
	}

	[LibraryImport("libc", EntryPoint = "getpwnam_r", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int GetPasswordEntry(string name, byte[] entry, byte[] text, nuint length, out nint found);

	[LibraryImport("netapi32.dll", EntryPoint = "NetUserGetLocalGroups", StringMarshalling = StringMarshalling.Utf16)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int GetUserLocalGroups(
		string? server,
		string user,
		int level,
		int flags,
		out nint buffer,
		int preferredLength,
		out int read,
		out int total);

	[LibraryImport("netapi32.dll", EntryPoint = "NetApiBufferFree")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
	private static partial int FreeBuffer(nint buffer);
}
