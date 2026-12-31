// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client.Middleware;

/// <summary>
/// What an SFTP client is about to do.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public enum SshSftpClientOperation
{
	/// <summary>Resolves a path.</summary>
	ResolvePath = 0,

	/// <summary>Reads the attributes of a path.</summary>
	ReadAttributes = 1,

	/// <summary>Changes the attributes of a path.</summary>
	SetAttributes = 2,

	/// <summary>Opens a file only to read it, or downloads it.</summary>
	OpenForReading = 3,

	/// <summary>Opens a file in a way that can change it or what is at its path, or uploads it.</summary>
	OpenForWriting = 4,

	/// <summary>Lists a folder.</summary>
	ReadDirectory = 5,

	/// <summary>Removes a file.</summary>
	Remove = 6,

	/// <summary>Creates a folder.</summary>
	CreateDirectory = 7,

	/// <summary>Removes a folder.</summary>
	RemoveDirectory = 8,

	/// <summary>Renames a path.</summary>
	Rename = 9,

	/// <summary>Reads where a symbolic link leads.</summary>
	ReadLink = 10,

	/// <summary>Creates a symbolic link.</summary>
	CreateSymbolicLink = 11,

	/// <summary>Creates a hard link.</summary>
	CreateHardLink = 12,

	/// <summary>Asks for the home folder of a user.</summary>
	ReadHomeDirectory = 13,

	/// <summary>Creates a folder of a name the server chooses.</summary>
	CreateTemporaryDirectory = 14,

	/// <summary>Asks how much room there is at a path.</summary>
	ReadSpace = 15,

	/// <summary>Has the server copy a file.</summary>
	CopyFile = 16,

	/// <summary>Sends a request of an extension of the application.</summary>
	Extension = 17,

	/// <summary>Locks a range of an open file.</summary>
	Lock = 18,

	/// <summary>Releases a lock on a range of an open file.</summary>
	Unlock = 19,
}
