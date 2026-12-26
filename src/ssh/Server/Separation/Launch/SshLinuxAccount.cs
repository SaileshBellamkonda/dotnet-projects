// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>The ids of the account a network process runs as.</summary>
/// <remarks>
/// <para>
/// The account database is asked with getpwnam_r(3), getgrgid_r(3) and getgrouplist(3), so that accounts of every name
/// service are found. A service account has a group of its own, with its name and no other member, is in no other group
/// and is not <c>nobody</c>: what a network process could read or change by its ids is then only what was given to it.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="User">The user id.</param>
/// <param name="Group">The id of the primary group.</param>
internal sealed partial record SshLinuxAccount(uint User, uint Group)
{
	// errno(3), from asm-generic/errno-base.h.
	private const int ERANGE = 34;

	// getpwnam_r(3): the buffer grows until the entry fits.
	private const int FIRST_BUFFER = 1024;
	private const int LARGEST_BUFFER = 1 << 20;

	// The account that other programs also run unrelated work as (user id 65534 on Linux).
	private const string NOBODY = "nobody";
	private const uint NOBODY_ID = 65534;

	/// <summary>Gets whether this account has the rights of root by its ids.</summary>
	/// <value><see langword="true"/> for user or group 0.</value>
	public bool IsPrivileged => User == 0 || Group == 0;

	/// <summary>Gets the account a server has its network processes take.</summary>
	/// <param name="separation">The settings of the server.</param>
	/// <returns>The account, or <see langword="null"/> when the settings keep the identity of the server.</returns>
	/// <exception cref="InvalidOperationException">
	/// Thrown when the account does not exist, is privileged or <c>nobody</c>, has a primary group that is not its own or
	/// is a member of another group.
	/// </exception>
	[SupportedOSPlatform("linux")]
	public static SshLinuxAccount? Of(SshServerSeparationOptions separation)
	{
		ArgumentNullException.ThrowIfNull(separation);

		if (separation.KeepsIdentity)
		{
			return null;
		}

		string name = separation.ServiceAccount;
		SshLinuxAccount account = Find(name)
			?? throw new InvalidOperationException($"The service account '{name}' does not exist.");

		if (account.IsPrivileged)
		{
			throw new InvalidOperationException($"The service account '{name}' is privileged.");
		}

		if (name == NOBODY || account.User == NOBODY_ID)
		{
			throw new InvalidOperationException($"The service account '{name}' is nobody, which other programs run as.");
		}

		if (!IsOwnGroup(name, account.Group))
		{
			throw new InvalidOperationException($"The primary group of the service account '{name}' is not its own.");
		}

		return IsInOtherGroups(name, account.Group)
			? throw new InvalidOperationException($"The service account '{name}' is a member of other groups.")
			: account;
	}

	/// <summary>Looks an account up by its name.</summary>
	/// <param name="name">The name.</param>
	/// <returns>The account, or <see langword="null"/> when there is none of this name.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the system cannot be asked.</exception>
	[SupportedOSPlatform("linux")]
	public static SshLinuxAccount? Find(string name)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		for (int length = FIRST_BUFFER; length <= LARGEST_BUFFER; length *= 4)
		{
			int error = FindEntry(name, out PasswordEntry entry, new byte[length], (nuint)length, out nint found);

			if (error == 0)
			{
				return found == 0 ? null : new SshLinuxAccount(entry.User, entry.Group);
			}

			if (error != ERANGE)
			{
				throw new InvalidOperationException($"The account '{name}' cannot be looked up: {Marshal.GetPInvokeErrorMessage(error)}.");
			}
		}

		throw new InvalidOperationException($"The entry of the account '{name}' is too large.");
	}

	// The group of the account's name, with nobody else listed as a member.
	[SupportedOSPlatform("linux")]
	private static bool IsOwnGroup(string name, uint group)
	{
		for (int length = FIRST_BUFFER; length <= LARGEST_BUFFER; length *= 4)
		{
			// The entry points into the buffer, which therefore must not move.
			byte[] buffer = GC.AllocateArray<byte>(length, pinned: true);
			int error = FindGroup(group, out GroupEntry entry, buffer, (nuint)length, out nint found);

			if (error == 0)
			{
				bool own = found != 0 && Marshal.PtrToStringUTF8(entry.Name) == name;

				for (int i = 0; own && Marshal.ReadIntPtr(entry.Members, i * nint.Size) is var member && member != 0; i++)
				{
					own = Marshal.PtrToStringUTF8(member) == name;
				}

				GC.KeepAlive(buffer);

				return own;
			}

			if (error != ERANGE)
			{
				throw new InvalidOperationException($"The group of the account '{name}' cannot be looked up: {Marshal.GetPInvokeErrorMessage(error)}.");
			}
		}

		throw new InvalidOperationException($"The group of the account '{name}' is too large.");
	}

	// getgrouplist(3) gives the primary group and every group that lists the account; -1 when they do not fit.
	[SupportedOSPlatform("linux")]
	private static bool IsInOtherGroups(string name, uint group)
	{
		Span<uint> groups = stackalloc uint[2];
		int count = groups.Length;

		return GroupsOf(name, group, groups, ref count) < 0 || count != 1;
	}

	/// <summary>Reads what <see cref="ToString"/> writes.</summary>
	/// <param name="text">The user id, a colon and the group id.</param>
	/// <returns>The account, or <see langword="null"/> when the text is not one of an unprivileged account.</returns>
	public static SshLinuxAccount? Parse(string text) =>
		text.Split(':') is [var user, var group]
			&& uint.TryParse(user, NumberStyles.None, CultureInfo.InvariantCulture, out uint userId)
			&& uint.TryParse(group, NumberStyles.None, CultureInfo.InvariantCulture, out uint groupId)
			&& userId is not (0 or uint.MaxValue)
			&& groupId is not (0 or uint.MaxValue)
				? new SshLinuxAccount(userId, groupId)
				: null;

	/// <inheritdoc/>
	public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{User}:{Group}");

	[LibraryImport("libc", EntryPoint = "getpwnam_r", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	[SupportedOSPlatform("linux")]
	private static partial int FindEntry(string name, out PasswordEntry entry, Span<byte> buffer, nuint length, out nint found);

	[LibraryImport("libc", EntryPoint = "getgrgid_r")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	[SupportedOSPlatform("linux")]
	private static partial int FindGroup(uint group, out GroupEntry entry, byte[] buffer, nuint length, out nint found);

	[LibraryImport("libc", EntryPoint = "getgrouplist", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	[SupportedOSPlatform("linux")]
	private static partial int GroupsOf(string name, uint group, Span<uint> groups, ref int count);

	// struct group of getgrgid_r(3), as grp.h declares it.
	[StructLayout(LayoutKind.Sequential)]
	private struct GroupEntry
	{
		public nint Name;
		public nint Password;
		public uint Group;
		public nint Members;
	}

	// struct passwd of getpwnam_r(3), as pwd.h declares it. Only the ids are read.
	[StructLayout(LayoutKind.Sequential)]
	private struct PasswordEntry
	{
		public nint Name;
		public nint Password;
		public uint User;
		public uint Group;
		public nint Information;
		public nint Folder;
		public nint Shell;
	}
}
