// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Frozen;

namespace GoldBull.Ssh.Sftp.Server;

// Specification: draft-ietf-secsh-filexfer-extensions-00 sections 2 to 8 (the names and requests);
// draft-ietf-secsh-filexfer-13 sections 4.2, 5 and 9 (names of its own and name@domain).
internal static class SshSftpExtensionNames
{
	public const string VENDOR_ID = "vendor-id";
	public const string VERSION_SELECT = "version-select";
	public const string VERSIONS = "versions";

	// Announced as one name, asked for under two.
	public const string CHECK_FILE = "check-file";
	public const string CHECK_FILE_HANDLE = "check-file-handle";
	public const string CHECK_FILE_NAME = "check-file-name";

	public const string SPACE_AVAILABLE = "space-available";
	public const string HOME_DIRECTORY = "home-directory";
	public const string COPY_FILE = "copy-file";
	public const string COPY_DATA = "copy-data";
	public const string MAKE_TEMPORARY_FOLDER = "make-temp-folder";

	// What the version packet names besides requests; the server writes these itself.
	private static readonly FrozenSet<string> _written = FrozenSet.Create(StringComparer.Ordinal, "newline", "supported", "supported2");

	// Names the drafts define and the server does not serve; a consumer can.
	private static readonly FrozenSet<string> _unserved = FrozenSet.Create(
		StringComparer.Ordinal,
		"get-temp-folder",
		"text-seek",
		"filename-charset",
		"filename-translation-control");

	// The printable characters of US-ASCII without the space and the comma, which separates names in a list.
	private static readonly SearchValues<char> _allowed = SearchValues.Create(
		"!\"#$%&'()*+-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~");

	/// <summary>Gets the names of what the server serves itself.</summary>
	public static FrozenSet<string> BuiltIn { get; } = FrozenSet.Create(
		StringComparer.Ordinal,
		VENDOR_ID,
		VERSION_SELECT,
		VERSIONS,
		CHECK_FILE,
		SPACE_AVAILABLE,
		HOME_DIRECTORY,
		COPY_FILE,
		COPY_DATA,
		MAKE_TEMPORARY_FOLDER);

	/// <summary>Gets a value that says whether a consumer can add an extension under the name.</summary>
	public static bool CanBeAdded(string name)
	{
		if (BuiltIn.Contains(name) || _unserved.Contains(name))
		{
			return true;
		}

		int at = name.IndexOf('@', StringComparison.Ordinal);

		return !_written.Contains(name)
			&& name.Length <= 64
			&& !name.AsSpan().ContainsAnyExcept(_allowed)
			&& at > 0 && at < name.Length - 1 && at == name.LastIndexOf('@');
	}
}
