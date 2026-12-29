// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Models;

/// <summary>
/// The attributes of a file, for every protocol version. An attribute that is <see langword="null"/> is not given.
/// </summary>
/// <remarks>
/// <para>
/// A version carries only the attributes it defines: version 3 numeric ids, size, permissions and two times in seconds;
/// later versions names of owner and group, more times with nanoseconds and the rest. Times keep 100 nanoseconds.
/// When attributes are set, those that are not given stay as they are.
/// </para>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 5; draft-ietf-secsh-filexfer-13 section 7.
/// </para>
/// </remarks>
public sealed record SshSftpAttributes
{
	/// <summary>Gets the file type.</summary>
	/// <value>The type.</value>
	public SshSftpFileType? Type { get; init; }

	/// <summary>Gets the size.</summary>
	/// <value>In bytes.</value>
	public ulong? Size { get; init; }

	/// <summary>Gets the space the file takes on the medium.</summary>
	/// <value>In bytes.</value>
	public ulong? AllocationSize { get; init; }

	/// <summary>Gets the numeric id of the owner, version 3.</summary>
	/// <value>Given with <see cref="GroupId"/>.</value>
	public uint? UserId { get; init; }

	/// <summary>Gets the numeric id of the group, version 3.</summary>
	/// <value>Given with <see cref="UserId"/>.</value>
	public uint? GroupId { get; init; }

	/// <summary>Gets the name of the owner, from version 4.</summary>
	/// <value>A name, or <c>user@domain</c>.</value>
	public string? Owner { get; init; }

	/// <summary>Gets the name of the group, from version 4.</summary>
	/// <value>A name, or <c>group@domain</c>.</value>
	public string? Group { get; init; }

	/// <summary>Gets the permission bits.</summary>
	/// <value>The POSIX mode bits of draft version 5; no type bits from version 5.</value>
	public uint? Permissions { get; init; }

	/// <summary>Gets the time of the last access.</summary>
	/// <value>The time.</value>
	public DateTimeOffset? AccessTime { get; init; }

	/// <summary>Gets the time of creation.</summary>
	/// <value>The time.</value>
	public DateTimeOffset? CreateTime { get; init; }

	/// <summary>Gets the time the content last changed.</summary>
	/// <value>The time.</value>
	public DateTimeOffset? ModifyTime { get; init; }

	/// <summary>Gets the time the attributes last changed.</summary>
	/// <value>The time.</value>
	public DateTimeOffset? ChangeTime { get; init; }

	/// <summary>Gets the further properties that are set.</summary>
	/// <value>Meaningful within <see cref="ValidAttributeBits"/>.</value>
	public SshSftpAttributeBits? AttributeBits { get; init; }

	/// <summary>Gets which further properties are told at all.</summary>
	/// <value>The bits <see cref="AttributeBits"/> speaks about.</value>
	public SshSftpAttributeBits? ValidAttributeBits { get; init; }

	/// <summary>Gets whether the file holds text.</summary>
	/// <value>The hint.</value>
	public SshSftpTextHint? TextHint { get; init; }

	/// <summary>Gets the media type.</summary>
	/// <value>A media type.</value>
	public string? MimeType { get; init; }

	/// <summary>Gets how many names the file has.</summary>
	/// <value>The link count.</value>
	public uint? LinkCount { get; init; }

	/// <summary>Gets the name as the file system holds it, when it is not UTF-8.</summary>
	/// <value>The raw name.</value>
	public ReadOnlyMemory<byte>? UntranslatedName { get; init; }

	/// <summary>Gets the access control list.</summary>
	/// <value>The list.</value>
	public SshSftpAccessControlList? AccessControlList { get; init; }

	/// <summary>Gets the extended attributes.</summary>
	/// <value>Empty when there are none.</value>
	public IReadOnlyList<SshSftpExtendedAttribute> ExtendedAttributes { get; init; } = [];
}
