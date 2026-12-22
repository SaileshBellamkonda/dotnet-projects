// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// The status codes of protocol versions 3 to 6.
/// </summary>
/// <remarks>
/// <para>
/// A version has the codes up to its own. The libraries turn a later code into the nearest one the session has, which
/// is mostly <see cref="Failure"/>.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 7; draft-ietf-secsh-filexfer-13 section 9.1.
/// </para>
/// </remarks>
[SuppressMessage("Design", "CA1028:Enum storage should be Int32", Justification = "The code is a uint32 on the wire.")]
public enum SshSftpStatusCode : uint
{
	/// <summary>Success.</summary>
	Ok = 0,

	/// <summary>Nothing is left to read.</summary>
	Eof = 1,

	/// <summary>The file does not exist.</summary>
	NoSuchFile = 2,

	/// <summary>The user may not do it.</summary>
	PermissionDenied = 3,

	/// <summary>It failed for no more specific reason.</summary>
	Failure = 4,

	/// <summary>The request is malformed.</summary>
	BadMessage = 5,

	/// <summary>No connection; a server never sends it.</summary>
	NoConnection = 6,

	/// <summary>The connection was lost; a server never sends it.</summary>
	ConnectionLost = 7,

	/// <summary>The operation is not supported.</summary>
	OperationUnsupported = 8,

	/// <summary>The handle is not valid.</summary>
	InvalidHandle = 9,

	/// <summary>The path does not exist.</summary>
	NoSuchPath = 10,

	/// <summary>The target already exists.</summary>
	FileAlreadyExists = 11,

	/// <summary>The medium is write protected.</summary>
	WriteProtect = 12,

	/// <summary>No medium is present.</summary>
	NoMedia = 13,

	/// <summary>The file system is full.</summary>
	NoSpaceOnFilesystem = 14,

	/// <summary>A quota would be passed.</summary>
	QuotaExceeded = 15,

	/// <summary>An owner or group name is unknown.</summary>
	UnknownPrincipal = 16,

	/// <summary>A lock stands against it.</summary>
	LockConflict = 17,

	/// <summary>The folder is not empty.</summary>
	DirectoryNotEmpty = 18,

	/// <summary>It is not a folder.</summary>
	NotADirectory = 19,

	/// <summary>The name is not valid.</summary>
	InvalidFilename = 20,

	/// <summary>Too many links, or a link that was not to be followed.</summary>
	LinkLoop = 21,

	/// <summary>It cannot be deleted.</summary>
	CannotDelete = 22,

	/// <summary>A value of the request is not valid.</summary>
	InvalidParameter = 23,

	/// <summary>It is a folder.</summary>
	FileIsADirectory = 24,

	/// <summary>A byte range lock stands against it.</summary>
	ByteRangeLockConflict = 25,

	/// <summary>A byte range lock is refused.</summary>
	ByteRangeLockRefused = 26,

	/// <summary>The file is about to be deleted.</summary>
	DeletePending = 27,

	/// <summary>The file is damaged.</summary>
	FileCorrupt = 28,

	/// <summary>The owner cannot be set.</summary>
	OwnerInvalid = 29,

	/// <summary>The group cannot be set.</summary>
	GroupInvalid = 30,

	/// <summary>No lock matches the range to unlock.</summary>
	NoMatchingByteRangeLock = 31,
}
