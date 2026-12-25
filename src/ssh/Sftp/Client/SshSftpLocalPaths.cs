// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Frozen;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>What of a name a server sends may become a local path.</summary>
/// <remarks>
/// <para>
/// A name is one part of a path or it is refused: the rules for separators, backslashes, drive prefixes and rooted names
/// hold on every platform, those for reserved names on Windows. A link that is already in the local folder is never
/// written through. The checks are made when a path is used; another program that changes the folder at the same time can
/// still get between a check and the use.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshSftpLocalPaths
{
	/// <summary>The end of the name a folder transfer writes a file under until it is whole.</summary>
	public const string PARTIAL_SUFFIX = ".sftp-part";

	private const int LONGEST_NAME = 255;

	private static readonly SearchValues<char> Separators = SearchValues.Create("/\\\0");

	// Besides the separators: what Windows takes in no name.
	private static readonly SearchValues<char> WindowsInvalid = SearchValues.Create(
		"<>:\"|?*\u0001\u0002\u0003\u0004\u0005\u0006\u0007\b\t\n\u000b\f\r\u000e\u000f"
		+ "\u0010\u0011\u0012\u0013\u0014\u0015\u0016\u0017\u0018\u0019\u001a\u001b\u001c\u001d\u001e\u001f");

	// Names Windows gives to devices, with or without an extension, from Microsoft Learn, "Naming Files, Paths, and
	// Namespaces" (https://learn.microsoft.com/windows/win32/fileio/naming-a-file). CONIN$ and CONOUT$ are not on its
	// list: they are our own addition, refused to be careful.
	private static readonly FrozenSet<string> Devices = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"CON", "PRN", "AUX", "NUL", "CONIN$", "CONOUT$",
		"COM0", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
		"LPT0", "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
		"COM\u00b9", "COM\u00b2", "COM\u00b3", "LPT\u00b9", "LPT\u00b2", "LPT\u00b3");

	/// <summary>Gets how names are told apart where they land.</summary>
	public static StringComparer Names { get; } = OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
		? StringComparer.OrdinalIgnoreCase
		: StringComparer.Ordinal;

	/// <summary>Gets a value that says whether a name is that of a file that is not whole.</summary>
	public static bool IsPartial(string name) => name.EndsWith(PARTIAL_SUFFIX, StringComparison.OrdinalIgnoreCase);

	/// <summary>Gets the name a file is written under until it is whole.</summary>
	/// <param name="name">The name of the file, without its folder.</param>
	/// <returns>The name with <see cref="PARTIAL_SUFFIX"/>; for a name with no room for that, a hash of it with it.</returns>
	public static string PartialName(string name)
	{
		byte[] bytes = Encoding.UTF8.GetBytes(name);

		return bytes.Length <= LONGEST_NAME - PARTIAL_SUFFIX.Length
			? name + PARTIAL_SUFFIX
			: Convert.ToHexStringLower(SHA256.HashData(bytes).AsSpan(0, 16)) + PARTIAL_SUFFIX;
	}

	/// <summary>Gets a value that says whether a name, which is not <c>.</c> or <c>..</c>, is one part of a local path.</summary>
	public static bool IsSafeName(string name) => IsSafeName(name, OperatingSystem.IsWindows());

	/// <summary>Gets a value that says whether a name is one part of a local path on Windows, or elsewhere.</summary>
	public static bool IsSafeName(string name, bool windows)
	{
		// Windows counts the characters of a name, the others the bytes of its UTF-8 form.
		if (name is "" or "." or ".."
			|| (windows ? name.Length : Encoding.UTF8.GetByteCount(name)) > LONGEST_NAME
			|| name.AsSpan().ContainsAny(Separators)
			|| (name.Length > 1 && name[1] == ':' && char.IsAsciiLetter(name[0])))
		{
			return false;
		}

		return !windows
			|| (!name.AsSpan().ContainsAny(WindowsInvalid)
				&& name[^1] is not ('.' or ' ')
				&& !Devices.Contains(name.Split('.')[0].TrimEnd(' ')));
	}

	/// <summary>Gets a value that says whether something at a local path is a symbolic link or a junction.</summary>
	public static bool IsLink(string path) => new FileInfo(path).LinkTarget is not null || new DirectoryInfo(path).LinkTarget is not null;

	/// <summary>Fails the transfer when reading or writing at a path would go through a link.</summary>
	/// <param name="path">The local path.</param>
	/// <param name="remotePath">The file or folder of the server that was to go there, or to come from there.</param>
	public static void RefuseLink(string path, string remotePath)
	{
		if (IsLink(path))
		{
			throw new SshSftpTransferException($"A link is in the way of the transfer: {path}") { RemotePath = remotePath };
		}
	}
}
