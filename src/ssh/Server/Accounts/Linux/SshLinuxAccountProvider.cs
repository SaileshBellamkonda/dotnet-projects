// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>Finds accounts in the account database of the system, whatever name service holds them.</summary>
/// <remarks>
/// <para>
/// The system is asked with getpwnam_r(3), getgrouplist(3) and getgrgid_r(3), so that accounts of every name service are
/// found, those of a domain included. The structures are those of the headers pwd.h and grp.h.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "A semaphore holds no handle unless its wait handle is asked for.")]
internal sealed partial class SshLinuxAccountProvider(SshOperatingSystemAccountOptions options, Func<string, SshAccount?>? find = null)
	: ISshAccountProvider
{
	// The longest login name of Linux: LOGIN_NAME_MAX (256, bits/local_lim.h) counts the zero that ends it.
	private const int LONGEST_NAME = 255;

	// errno(3) of asm-generic/errno-base.h. getpwnam(3) names those that can mean that there is no entry.
	private const int ENOENT = 2;
	private const int ESRCH = 3;
	private const int ERANGE = 34;

	// getpwnam_r(3): the buffer grows until the entry fits.
	private const int FIRST_BUFFER = 1024;
	private const int LARGEST_BUFFER = 1 << 20;

	// NGROUPS_MAX of linux/limits.h.
	private const int MOST_GROUPS = 65536;

	// A name service that does not answer holds this many threads and no more.
	private readonly SemaphoreSlim _lookups = new(Math.Max(1, options.MaximumAccountLookups));
	private readonly Func<string, SshAccount?> _find = find ?? Find;

	/// <summary>Says whether a text can be the name of an account.</summary>
	/// <param name="name">The name the client sent.</param>
	/// <returns>
	/// <see langword="false"/> for an empty or over-long name, one that is not valid text, holds a control character, or
	/// holds <c>:</c> or <c>/</c>, which the fields of passwd(5) and a path cannot.
	/// </returns>
	public static bool IsAccountName(string name)
	{
		ArgumentNullException.ThrowIfNull(name);

		if (name.Length is 0 or > LONGEST_NAME || name is "." or "..")
		{
			return false;
		}

		int bytes = 0;

		for (ReadOnlySpan<char> rest = name; !rest.IsEmpty;)
		{
			if (Rune.DecodeFromUtf16(rest, out Rune rune, out int used) != OperationStatus.Done
				|| Rune.IsControl(rune)
				|| rune.Value is ':' or '/')
			{
				return false;
			}

			bytes += rune.Utf8SequenceLength;
			rest = rest[used..];
		}

		return bytes <= LONGEST_NAME;
	}

	/// <summary>Says whether the rule of the accounts with user id 0 lets a login go on.</summary>
	/// <param name="account">The account.</param>
	/// <param name="methods">The authentication methods that passed.</param>
	/// <returns>
	/// <see langword="true"/> for another account, and for one with user id 0 that the settings name when every method that
	/// passed is a key or Kerberos.
	/// </returns>
	public bool AllowsLogin(SshAccount account, IReadOnlyList<string> methods)
	{
		ArgumentNullException.ThrowIfNull(account);
		ArgumentNullException.ThrowIfNull(methods);

		return account.Id != "0"
			|| (options.PrivilegedAccounts.Contains(account.Name, StringComparer.Ordinal)
				&& methods.Count > 0
				&& methods.All(IsKeyMethod));
	}

	// What proves who the user is by a key or by Kerberos (RFC 4252 section 7, RFC 4462 sections 3 and 4).
	private static bool IsKeyMethod(string method) => method is "publickey" or "gssapi-with-mic" or "gssapi-keyex";

	/// <inheritdoc />
	public async ValueTask<SshAccount?> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);

		if (!IsAccountName(userName))
		{
			return null;
		}

		await _lookups.WaitAsync(cancellationToken).ConfigureAwait(false);

		// Asking a domain can block for long. The caller then gives up the wait, not the call, which keeps its slot until it
		// returns: hence no token here.
		Task<SshAccount?> lookup = Task.Run(
			() =>
			{
				try
				{
					return _find(userName);
				}
				finally
				{
					_ = _lookups.Release();
				}
			},
			CancellationToken.None);

		return await lookup.WaitAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Asks the system, on the calling thread.</summary>
	/// <param name="userName">A name that <see cref="IsAccountName"/> takes.</param>
	/// <returns>The account, or <see langword="null"/>.</returns>
	/// <exception cref="IOException">Thrown when the system cannot be asked.</exception>
	internal static SshAccount? Find(string userName)
	{
		for (int length = FIRST_BUFFER; length <= LARGEST_BUFFER; length *= 4)
		{
			// The entry points into the buffer, which therefore must not move.
			byte[] buffer = GC.AllocateArray<byte>(length, pinned: true);
			int error = FindEntry(userName, out PasswordEntry entry, buffer, (nuint)length, out nint found);

			if (error == ERANGE)
			{
				continue;
			}

			if (found == 0)
			{
				return error is 0 or ENOENT or ESRCH ? null : throw Failed("account", error);
			}

			// The name of the database from here on: a name service may match without regard to case.
			string name = Text(entry.Name);
			string shell = Text(entry.Shell);

			SshAccount account = new()
			{
				Name = name,
				Id = entry.User.ToString(CultureInfo.InvariantCulture),
				HomeDirectory = Text(entry.Folder),
				// passwd(5): an empty field stands for /bin/sh.
				Shell = shell.Length == 0 ? "/bin/sh" : shell,
				Groups = [.. GroupsOf(name, entry.Group).Select(static id => new SshAccountGroup(id.ToString(CultureInfo.InvariantCulture), GroupName(id)))],
			};

			GC.KeepAlive(buffer);

			return account;
		}

		throw new IOException("The entry of the account is too large.", ERANGE);
	}

	// The primary group first, then the others (getgrouplist(3)).
	private static IEnumerable<uint> GroupsOf(string name, uint primary)
	{
		int count = 64;

		while (true)
		{
			uint[] groups = new uint[count];
			int size = count;

			if (ListGroups(name, primary, groups, ref size) >= 0)
			{
				return groups.Take(size).Where(group => group != primary).Distinct().Prepend(primary);
			}

			if (count >= MOST_GROUPS)
			{
				throw new IOException("The account is in too many groups.", ERANGE);
			}

			count = Math.Min(Math.Max(size, count * 2), MOST_GROUPS);
		}
	}

	// The identifier stands for a group without a name.
	private static string GroupName(uint group)
	{
		for (int length = FIRST_BUFFER; length <= LARGEST_BUFFER; length *= 4)
		{
			byte[] buffer = GC.AllocateArray<byte>(length, pinned: true);
			int error = FindGroup(group, out GroupEntry entry, buffer, (nuint)length, out nint found);

			if (error != ERANGE)
			{
				if (found == 0 && error is not (0 or ENOENT or ESRCH))
				{
					throw Failed("group", error);
				}

				string name = found == 0 ? group.ToString(CultureInfo.InvariantCulture) : Text(entry.Name);
				GC.KeepAlive(buffer);

				return name;
			}
		}

		throw new IOException("The entry of a group is too large.", ERANGE);
	}

	private static string Text(nint pointer) => Marshal.PtrToStringUTF8(pointer) ?? "";

	private static IOException Failed(string what, int error) =>
		new($"The {what} cannot be looked up: {Marshal.GetPInvokeErrorMessage(error)}.", error);

	[LibraryImport("libc", EntryPoint = "getpwnam_r", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int FindEntry(string name, out PasswordEntry entry, byte[] buffer, nuint length, out nint found);

	[LibraryImport("libc", EntryPoint = "getgrgid_r")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int FindGroup(uint group, out GroupEntry entry, byte[] buffer, nuint length, out nint found);

	[LibraryImport("libc", EntryPoint = "getgrouplist", StringMarshalling = StringMarshalling.Utf8)]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial int ListGroups(string name, uint group, [Out] uint[] groups, ref int count);

	// struct passwd of pwd.h.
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

	// struct group of grp.h.
	[StructLayout(LayoutKind.Sequential)]
	private struct GroupEntry
	{
		public nint Name;
		public nint Password;
		public uint Group;
		public nint Members;
	}
}
