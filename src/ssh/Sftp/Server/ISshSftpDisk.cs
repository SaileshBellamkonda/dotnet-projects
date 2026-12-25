// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>What is at a name: how the disk spells it, what it is like and whether it is a link.</summary>
internal sealed record SshSftpDiskItem(string Name, SshSftpAttributes Attributes, bool IsLink);

/// <summary>
/// One folder of a local disk, reached name by name, with what differs between operating systems behind it.
/// </summary>
/// <remarks>
/// <para>
/// A path is the names below the folder, one part each and never <c>.</c> or <c>..</c>. No member follows a link: it
/// fails when a name on the way has become one, and a last name that is a link is the thing operated on. Members throw
/// <see cref="SshSftpException"/>, whose text names no path of the host.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal interface ISshSftpDisk : IDisposable
{
	/// <summary>Tells whether a name can be used; one the system reads as something else cannot.</summary>
	bool IsNameAllowed(string name);

	/// <summary>Gets what is at a path, or <see langword="null"/> when the last name is missing.</summary>
	SshSftpDiskItem? Find(string[] path);

	/// <summary>Gets what a link holds, as the disk holds it.</summary>
	string ReadLink(string[] path);

	/// <summary>Tells whether what a link holds starts at a root of the system.</summary>
	bool IsRooted(string target);

	/// <summary>
	/// Gets the names below the folder that a rooted target goes through, <c>..</c> included, or <see langword="null"/>
	/// when it starts elsewhere.
	/// </summary>
	string[]? BelowRoot(string target);

	/// <summary>Gets what a link holds to lead to names below the folder.</summary>
	string RootedTarget(string[] path);

	/// <summary>Gets what a link holds to lead where a relative target of a client says.</summary>
	string RelativeTarget(string target);

	/// <summary>Opens a regular file.</summary>
	SafeFileHandle Open(string[] path, SshSftpOpenRequest request);

	/// <summary>Closes a file, removing it when its request asked for that.</summary>
	void Close(string[] path, SafeFileHandle file, SshSftpOpenRequest request);

	/// <summary>Opens a folder.</summary>
	SafeFileHandle OpenFolder(string[] path);

	/// <summary>Lists an open folder; a link is listed as itself.</summary>
	IEnumerable<SshSftpEntry> List(SafeFileHandle folder, string[] path);

	/// <summary>Gets the attributes of an open file.</summary>
	SshSftpAttributes Describe(SafeFileHandle file);

	/// <summary>Gets where an open file is, the same for every name and handle of it.</summary>
	(ulong Volume, ulong File) Identify(SafeFileHandle file);

	/// <summary>Gets the attributes the disk can set, as the flags of an <c>ATTRS</c> of version 6.</summary>
	uint SettableAttributes { get; }

	/// <summary>Sets attributes of an open file.</summary>
	void Change(SafeFileHandle file, SshSftpAttributes attributes);

	/// <summary>Sets attributes of what is at a path, which must not be a link.</summary>
	void Change(string[] path, SshSftpAttributes attributes);

	/// <summary>Removes a file or a link.</summary>
	void RemoveFile(string[] path);

	/// <summary>Removes an empty folder.</summary>
	void RemoveFolder(string[] path);

	/// <summary>Makes a folder.</summary>
	void MakeFolder(string[] path, SshSftpAttributes attributes);

	/// <summary>Renames; without leave to replace, a target that exists stays.</summary>
	void Move(string[] from, string[] to, bool replace);

	/// <summary>Makes a symbolic link that holds a target.</summary>
	void MakeSymbolicLink(string[] path, string target);

	/// <summary>Makes a further name of a regular file.</summary>
	void MakeHardLink(string[] path, string[] existing);

	/// <summary>Gets the room of the file system a path lies in.</summary>
	SshSftpSpace Space(string[] path);
}
