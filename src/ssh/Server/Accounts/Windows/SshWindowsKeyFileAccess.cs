// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

using GoldBull.Ssh.Keys;

using Microsoft.Win32.SafeHandles;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Reads the key files of one user, checking every folder on the way and the file as it is opened.</summary>
/// <remarks>
/// <para>
/// The path is walked from the drive one name at a time with NtCreateFile and FILE_OPEN_REPARSE_POINT; each folder is
/// held open, without sharing deletion, while the next name is opened, and a reparse point is refused. The profile folder,
/// every folder below it and the file have to belong to the user, the system or the administrators, and nobody else may be
/// allowed to write them. The caller is a process of the user (<see cref="SshWindowsKeyReaderRole"/>), so the system
/// decides what the user may open. An open never waits for the owner of an opportunistic lock to give it up: with
/// FILE_COMPLETE_IF_OPLOCKED it returns at once, and such an object is refused. The final path of the opened file is compared
/// with the one asked for
/// (<see href="https://learn.microsoft.com/en-us/windows/win32/api/winternl/nf-winternl-ntcreatefile">NtCreateFile</see>,
/// <see href="https://learn.microsoft.com/en-us/windows/win32/fileio/file-security-and-access-rights">file rights</see>).
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
/// <param name="user">The user whose files are read.</param>
/// <param name="profile">The profile folder of the user, a local path.</param>
/// <param name="maximum">The most bytes of a file that are read; one more shows that there are more.</param>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsKeyFileAccess(SecurityIdentifier user, string profile, int maximum) : ISshKeyFileAccess
{
	// Rights that change a file or a folder or who may (WinNT.h): write and append data, extended attributes and
	// attributes, delete child, delete, write the list and the owner, and the generic rights that hold them.
	private const int WRITING = 0x2 | 0x4 | 0x10 | 0x40 | 0x100 | 0x10000 | 0x40000 | 0x80000 | 0x40000000 | 0x10000000;

	private static readonly SecurityIdentifier System = new(WellKnownSidType.LocalSystemSid, domainSid: null);
	private static readonly SecurityIdentifier Administrators = new(WellKnownSidType.BuiltinAdministratorsSid, domainSid: null);
	private static readonly SecurityIdentifier OwnerRights = new("S-1-3-4");

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a folder or the file is refused or cannot be opened.</exception>
	public ValueTask<Stream?> OpenReadAsync(string path, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrEmpty(path);
		cancellationToken.ThrowIfCancellationRequested();
		byte[]? content = Read(path);

		// Read here and whole, so that nothing is left to read later.
		return new ValueTask<Stream?>(content is null ? null : new MemoryStream(content, writable: false));
	}

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: the files are only read.</exception>
	public ValueTask<IAsyncDisposable> LockAsync(string path, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The key files are only read.");

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: the files are only read.</exception>
	public ValueTask ReplaceAsync(string path, ReadOnlyMemory<byte> content, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The key files are only read.");

	// Null when a name on the way is not there.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Each handle is disposed of in the finally block.")]
	private byte[]? Read(string path)
	{
		List<SafeFileHandle> held = [];

		try
		{
			if (Walk(path, toFile: true, make: null, held) is not { } last)
			{
				return null;
			}

			Confirm(last, path);

			using FileStream stream = new(new SafeFileHandle(last.DangerousGetHandle(), ownsHandle: false), FileAccess.Read);
			byte[] content = new byte[Math.Min(stream.Length, (long)maximum + 1)];
			stream.ReadExactly(content);

			return content;
		}
		catch (IOException exception)
		{
			throw new SshKeyException($"'{path}' cannot be read: {exception.Message}", exception);
		}
		finally
		{
			Release(held);
		}
	}

	/// <summary>Opens and checks a folder and every folder above it, and holds them so that none can be renamed or removed.</summary>
	/// <param name="folder">A folder below the profile folder.</param>
	/// <param name="make">Makes a missing folder below the profile folder; <see langword="null"/> leaves it missing.</param>
	/// <returns>What holds them, or <see langword="null"/> when a folder is not there.</returns>
	/// <exception cref="SshKeyException">Thrown when a folder is refused or cannot be opened.</exception>
	public IDisposable? Hold(string folder, Action<string>? make)
	{
		List<SafeFileHandle> held = [];
		bool reached = false;

		try
		{
			reached = Walk(folder, toFile: false, make, held) is not null;

			return reached ? new Held(held) : null;
		}
		finally
		{
			if (!reached)
			{
				Release(held);
			}
		}
	}

	/// <summary>Refuses a file that would be replaced and is not a regular file of the user alone. One not there is fine.</summary>
	/// <param name="path">A file below the profile folder, in a folder that is held.</param>
	/// <exception cref="SshKeyException">Thrown when the file is refused.</exception>
	public void DemandReplaceable(string path)
	{
		using SafeFileHandle? target = Open(path, file: true, owned: true);

		if (target is null)
		{
			return;
		}

		Check(target, path, file: true, owned: true);
		Confirm(target, path);

		if (SecurityOf(target, path).Owner != user)
		{
			throw Unsafe($"'{path}' belongs to another user.");
		}
	}

	/// <summary>Checks a file that was opened by name: that it is where the name says, and of the user alone.</summary>
	/// <param name="file">The handle, with the right to read its security.</param>
	/// <param name="path">The name it was opened by.</param>
	/// <exception cref="SshKeyException">Thrown when the file is refused.</exception>
	public void Verify(SafeFileHandle file, string path)
	{
		Check(file, path, file: true, owned: true);
		Confirm(file, path);
	}

	private static void Release(List<SafeFileHandle> held)
	{
		foreach (SafeFileHandle handle in held)
		{
			handle.Dispose();
		}
	}

	// Opens each name of the path in turn and checks it; what is opened is added to what is held. Gives the last one, or
	// null when a name is not there.
	private SafeFileHandle? Walk(string path, bool toFile, Action<string>? make, List<SafeFileHandle> held)
	{
		string root = Path.GetPathRoot(path) ?? "";

		bool below = path.StartsWith(profile + "\\", StringComparison.OrdinalIgnoreCase)
			|| (!toFile && path.Equals(profile, StringComparison.OrdinalIgnoreCase));

		if (!IsLocal(path) || !below)
		{
			throw Unsafe($"'{path}' is not a path below the profile folder '{profile}'.");
		}

		string[] names = path[root.Length..].Split('\\');

		if (Array.Exists(names, static name => name is "" or "." or ".." || name.Contains(':', StringComparison.Ordinal)))
		{
			throw Unsafe($"'{path}' is not a path of a key file.");
		}

		string reached = root;

		for (int i = -1; i < names.Length; i++)
		{
			if (i >= 0)
			{
				reached = Path.Combine(reached, names[i]);
			}

			bool file = toFile && i == names.Length - 1;
			bool owned = reached.Length >= profile.Length;
			SafeFileHandle? handle = Open(reached, file, owned);

			if (handle is null && make is not null && !file && reached.Length > profile.Length)
			{
				make(reached);
				handle = Open(reached, file, owned);
			}

			if (handle is null)
			{
				return null;
			}

			held.Add(handle);
			Check(handle, reached, file, owned);
		}

		return held[^1];
	}

	private sealed class Held(List<SafeFileHandle> handles) : IDisposable
	{
		public void Dispose() => Release(handles);
	}

	/// <summary>Says whether a path is one on a drive of this computer, not one of a share or a device.</summary>
	/// <param name="path">The path.</param>
	/// <returns><see langword="true"/> for one that starts with a drive letter, a colon and a backslash.</returns>
	internal static bool IsLocal(string path) =>
		path.Length > 3 && char.IsAsciiLetter(path[0]) && path[1] == ':' && path[2] == '\\';

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The handle is returned, or disposed of when invalid.")]
	private SafeFileHandle? Open(string path, bool file, bool owned)
	{
		// The list is read below the profile only, so the folders above it need not let the user read theirs.
		uint access = SYNCHRONIZE | (file ? GENERIC_READ | READ_CONTROL
			: FILE_TRAVERSE | FILE_READ_ATTRIBUTES | (owned ? READ_CONTROL : 0));
		(SafeFileHandle handle, int status) = Create();

		if (status == STATUS_OPLOCK_BREAK_IN_PROGRESS)
		{
			handle.Dispose();

			throw Unsafe($"'{path}' is held by an opportunistic lock.");
		}

		if (status >= 0)
		{
			return handle;
		}

		handle.Dispose();
		int error = ErrorOfNtStatus(status);

		return error is ERROR_FILE_NOT_FOUND or ERROR_PATH_NOT_FOUND
			? null
			: throw Unsafe(string.Create(CultureInfo.InvariantCulture, $"'{path}': status 0x{status:X8}, {Describe("NtCreateFile", error)}"));

		unsafe (SafeFileHandle, int) Create()
		{
			// The path as the object manager names it.
			string name = @"\??\" + path;

			fixed (char* text = name)
			{
				CountedString counted = new()
				{
					Length = (ushort)(name.Length * sizeof(char)),
					MaximumLength = (ushort)(name.Length * sizeof(char)),
					Buffer = (nint)text,
				};
				ObjectAttributes attributes = new()
				{
					Length = sizeof(ObjectAttributes),
					ObjectName = (nint)(&counted),
					Attributes = OBJ_CASE_INSENSITIVE,
				};
				int result = CreateFile(
					out SafeFileHandle created,
					access,
					in attributes,
					out _,
					allocationSize: 0,
					fileAttributes: 0,
					// Held without sharing deletion, a folder can neither be renamed nor removed while the walk goes on.
					file ? FILE_SHARE_READ : FILE_SHARE_READ | FILE_SHARE_WRITE,
					FILE_OPEN,
					FILE_SYNCHRONOUS_IO_NONALERT | FILE_COMPLETE_IF_OPLOCKED | FILE_OPEN_FOR_BACKUP_INTENT | FILE_OPEN_REPARSE_POINT,
					extendedAttributes: 0,
					extendedAttributesLength: 0);

				return (created, result);
			}
		}
	}

	// Owned says that the object is the profile folder or below it, which only the user and the system may change.
	private void Check(SafeFileHandle handle, string path, bool file, bool owned)
	{
		if (!GetFileInformation(handle, out FileInformation information))
		{
			throw Unsafe($"'{path}': {Describe("GetFileInformationByHandle", Marshal.GetLastPInvokeError())}");
		}

		if ((information.Attributes & FILE_ATTRIBUTE_REPARSE_POINT) != 0)
		{
			throw Unsafe($"'{path}' is a reparse point.");
		}

		bool folder = (information.Attributes & FILE_ATTRIBUTE_DIRECTORY) != 0;

		if (file ? folder || GetFileType(handle) != FILE_TYPE_DISK : !folder)
		{
			throw Unsafe(file ? $"'{path}' is not a regular file." : $"'{path}' is not a folder.");
		}

		if (!owned)
		{
			return;
		}

		RawSecurityDescriptor security = SecurityOf(handle, path);

		if (security.Owner is not { } owner || !Trusted(owner))
		{
			throw Unsafe($"'{path}' belongs to {security.Owner?.Value ?? "nobody"}.");
		}

		if (security.DiscretionaryAcl is not { } list)
		{
			throw Unsafe($"'{path}' has no access control list, so anybody may write it.");
		}

		foreach (GenericAce entry in list)
		{
			// An entry that is only passed on does not apply to this object.
			if ((entry.AceFlags & AceFlags.InheritOnly) != 0
				|| entry is KnownAce { AceType: AceType.AccessDenied or AceType.AccessDeniedCallback or AceType.AccessDeniedObject or AceType.AccessDeniedCallbackObject })
			{
				continue;
			}

			// What is not understood counts as writing for somebody else.
			if (entry is not KnownAce known)
			{
				throw Unsafe($"'{path}' has an access control entry of type {entry.AceType}.");
			}

			if ((known.AccessMask & WRITING) != 0 && !Trusted(known.SecurityIdentifier) && known.SecurityIdentifier != OwnerRights)
			{
				throw Unsafe(string.Create(
					CultureInfo.InvariantCulture,
					$"'{path}' can be written by {known.SecurityIdentifier.Value} (rights 0x{known.AccessMask:X})."));
			}
		}
	}

	private bool Trusted(SecurityIdentifier identifier) => identifier == user || identifier == System || identifier == Administrators;

	private static RawSecurityDescriptor SecurityOf(SafeFileHandle handle, string path)
	{
		const uint WANTED = OWNER_SECURITY_INFORMATION | DACL_SECURITY_INFORMATION;
		_ = GetObjectSecurity(handle, WANTED, descriptor: null, 0, out int needed);
		byte[] descriptor = new byte[Math.Max(needed, 0)];

		return needed > 0 && GetObjectSecurity(handle, WANTED, descriptor, descriptor.Length, out _)
			? new RawSecurityDescriptor(descriptor, 0)
			: throw Unsafe($"'{path}': {Describe("GetKernelObjectSecurity", Marshal.GetLastPInvokeError())}");
	}

	// A name that was swapped during the walk would end somewhere else.
	private static void Confirm(SafeFileHandle file, string path)
	{
		char[] final = new char[32768];
		uint length = GetFinalPathName(file, final, (uint)final.Length, flags: 0);

		if (length == 0 || length >= final.Length)
		{
			throw Unsafe($"'{path}': {Describe("GetFinalPathNameByHandle", Marshal.GetLastPInvokeError())}");
		}

		string reached = new(final, 0, (int)length);

		if (!reached.Equals(@"\\?\" + path, StringComparison.OrdinalIgnoreCase))
		{
			throw Unsafe($"'{path}' leads to '{reached}'.");
		}
	}

	private static SshKeyException Unsafe(string message) => new(message) { Failure = SshKeyFailure.UnsafePermissions };
}
