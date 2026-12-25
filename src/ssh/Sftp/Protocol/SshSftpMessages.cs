// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Protocol;

/// <summary>
/// One SFTP packet, as the same value for every version of the protocol.
/// </summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-13 section 4.
/// </para>
/// </remarks>
public abstract record SshSftpMessage;

/// <summary>The first packet of a client.</summary>
/// <param name="Version">The highest version the client offers.</param>
/// <param name="Extensions">The extensions it names; only version 3 sends any here.</param>
public sealed record SshSftpInitMessage(int Version, IReadOnlyList<SshSftpExtension> Extensions) : SshSftpMessage;

/// <summary>The answer of a server to the first packet.</summary>
/// <param name="Version">The version both sides use.</param>
/// <param name="Extensions">What the server offers beyond it.</param>
public sealed record SshSftpVersionMessage(int Version, IReadOnlyList<SshSftpExtension> Extensions) : SshSftpMessage;

/// <summary>A packet that carries the identifier of a request.</summary>
/// <param name="RequestId">The identifier of the request.</param>
public abstract record SshSftpIdentifiedMessage(uint RequestId) : SshSftpMessage;

/// <summary><c>OPEN</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Path">The file.</param>
/// <param name="Request">How it is opened.</param>
public sealed record SshSftpOpenMessage(uint RequestId, string Path, SshSftpOpenRequest Request) : SshSftpIdentifiedMessage(RequestId);

/// <summary>A request on a handle alone: <c>CLOSE</c>, <c>FSTAT</c> or <c>READDIR</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Type">The packet type.</param>
/// <param name="Handle">The handle.</param>
public sealed record SshSftpHandleMessage(uint RequestId, byte Type, ReadOnlyMemory<byte> Handle) : SshSftpIdentifiedMessage(RequestId);

/// <summary>
/// A request on a path alone: <c>LSTAT</c>, <c>STAT</c>, <c>OPENDIR</c>, <c>REMOVE</c>, <c>RMDIR</c>, <c>REALPATH</c> or
/// <c>READLINK</c>.
/// </summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Type">The packet type.</param>
/// <param name="Path">The path.</param>
public sealed record SshSftpPathMessage(uint RequestId, byte Type, string Path) : SshSftpIdentifiedMessage(RequestId)
{
	/// <summary>Gets what a <c>REALPATH</c> is to check, from version 6.</summary>
	/// <value>
	/// 0 when the request does not say, 1 to check nothing, 2 to describe what is there if anything is, 3 to require that
	/// it is there.
	/// </value>
	public byte RealPathControl { get; init; }

	/// <summary>Gets the paths a <c>REALPATH</c> puts after <see cref="Path"/> in turn, from version 6.</summary>
	/// <value>None unless <see cref="RealPathControl"/> is given.</value>
	public IReadOnlyList<string> ComposePaths { get; init; } = [];
}

/// <summary><c>SETSTAT</c> or <c>MKDIR</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Type">The packet type.</param>
/// <param name="Path">The path.</param>
/// <param name="Attributes">The attributes to set.</param>
public sealed record SshSftpPathAttributesMessage(uint RequestId, byte Type, string Path, SshSftpAttributes Attributes) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>FSETSTAT</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Handle">The handle.</param>
/// <param name="Attributes">The attributes to set.</param>
public sealed record SshSftpHandleAttributesMessage(uint RequestId, ReadOnlyMemory<byte> Handle, SshSftpAttributes Attributes) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>READ</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Handle">The file.</param>
/// <param name="Offset">Where to start.</param>
/// <param name="Length">The most bytes wanted.</param>
public sealed record SshSftpReadMessage(uint RequestId, ReadOnlyMemory<byte> Handle, ulong Offset, uint Length) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>WRITE</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Handle">The file.</param>
/// <param name="Offset">Where to start.</param>
/// <param name="Data">The bytes.</param>
public sealed record SshSftpWriteMessage(uint RequestId, ReadOnlyMemory<byte> Handle, ulong Offset, ReadOnlyMemory<byte> Data) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>RENAME</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="OldPath">The path as it is.</param>
/// <param name="NewPath">The path it gets.</param>
/// <param name="Options">How to rename; none before version 5.</param>
public sealed record SshSftpRenameMessage(uint RequestId, string OldPath, string NewPath, SshSftpRenameOptions Options) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>SYMLINK</c>, or <c>LINK</c> from version 6.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="LinkPath">The link to make.</param>
/// <param name="TargetPath">What it points to.</param>
/// <param name="Symbolic">Whether the link is symbolic.</param>
public sealed record SshSftpLinkMessage(uint RequestId, string LinkPath, string TargetPath, bool Symbolic) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>BLOCK</c>, or <c>UNBLOCK</c> when no mode is set.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Handle">The file.</param>
/// <param name="Offset">Where the range starts.</param>
/// <param name="Length">The length of the range.</param>
/// <param name="Modes">What is locked against others.</param>
public sealed record SshSftpLockMessage(uint RequestId, ReadOnlyMemory<byte> Handle, ulong Offset, ulong Length, SshSftpLockModes Modes) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>EXTENDED</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Name">The name of the extension request.</param>
/// <param name="Data">Its fields.</param>
public sealed record SshSftpExtendedMessage(uint RequestId, string Name, ReadOnlyMemory<byte> Data) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>STATUS</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Code">The result. A number this library does not know reads as <see cref="SshSftpStatusCode.Failure"/>.</param>
/// <param name="Message">Text for people.</param>
public sealed record SshSftpStatusMessage(uint RequestId, SshSftpStatusCode Code, string Message) : SshSftpIdentifiedMessage(RequestId)
{
	/// <summary>Gets the names the data of an unknown principal status holds, from version 5.</summary>
	/// <value>Empty for every other status.</value>
	public IReadOnlyList<string> UnknownPrincipals { get; init; } = [];
}

/// <summary><c>HANDLE</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Handle">The handle, at most 256 bytes.</param>
public sealed record SshSftpHandleReplyMessage(uint RequestId, ReadOnlyMemory<byte> Handle) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>DATA</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Data">The bytes.</param>
/// <param name="EndOfFile">Whether the file ends here; only version 6 says so.</param>
public sealed record SshSftpDataMessage(uint RequestId, ReadOnlyMemory<byte> Data, bool EndOfFile) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>NAME</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Entries">The names with their attributes.</param>
/// <param name="EndOfList">Whether the list ends here; only version 6 says so.</param>
public sealed record SshSftpNameMessage(uint RequestId, IReadOnlyList<SshSftpEntry> Entries, bool EndOfList) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>ATTRS</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Attributes">The attributes.</param>
public sealed record SshSftpAttributesMessage(uint RequestId, SshSftpAttributes Attributes) : SshSftpIdentifiedMessage(RequestId);

/// <summary><c>EXTENDED_REPLY</c>.</summary>
/// <param name="RequestId">The identifier of the request.</param>
/// <param name="Data">The fields of the reply.</param>
public sealed record SshSftpExtendedReplyMessage(uint RequestId, ReadOnlyMemory<byte> Data) : SshSftpIdentifiedMessage(RequestId);
