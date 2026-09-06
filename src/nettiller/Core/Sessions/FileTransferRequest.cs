// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Describes one SCP transfer.
/// </summary>
/// <remarks>
/// <para>
/// An upload names exactly one source, <see cref="LocalPath"/> or <see cref="Content"/>; a download names a
/// <see cref="LocalPath"/> and no content. Anything else is rejected with <see cref="ArgumentException"/> before a
/// connection is opened, and <see cref="Overwrite"/> never relaxes that.
/// </para>
/// <para>
/// <b>Absent versus empty content.</b> <see cref="Content"/> is a nullable <see cref="ReadOnlyMemory{T}"/>: <see langword="null"/>
/// means "no content", while a present but empty value is an upload of an empty file. Assigning a <see langword="null"/>
/// <c>byte[]</c> to it yields the second, not the first (the array converts to an empty, present value), so code that maps an
/// optional payload must assign <see langword="null"/> explicitly when there is none.
/// </para>
/// </remarks>
public sealed record FileTransferRequest
{
	/// <summary>Gets the transfer direction.</summary>
	/// <value>A <see cref="FileTransferDirection"/>.</value>
	public FileTransferDirection Direction { get; init; }

	/// <summary>Gets the path on the device.</summary>
	/// <value>A remote path.</value>
	public required string RemotePath { get; init; }

	/// <summary>Gets the local path, confined to <see cref="NetTillerOptions.FileTransferRoot"/>.</summary>
	/// <value>A path relative to the transfer root, or <see langword="null"/> when <see cref="Content"/> is used.</value>
	public string? LocalPath { get; init; }

	/// <summary>Gets in-memory content to upload (put only).</summary>
	/// <value>The bytes, or <see langword="null"/> when the upload comes from <see cref="LocalPath"/>. Empty (but not <see langword="null"/>) content uploads an empty file.</value>
	public ReadOnlyMemory<byte>? Content { get; init; }

	/// <summary>Gets the device file system to use (for example <c>flash:</c>); auto-detected when <see langword="null"/>.</summary>
	/// <value>A file system name, or <see langword="null"/>.</value>
	public string? FileSystem { get; init; }

	/// <summary>Gets whether an existing destination may be replaced.</summary>
	/// <value><see langword="false"/> by default.</value>
	public bool Overwrite { get; init; }

	/// <summary>Gets whether to verify the transferred file's hash on the device.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool VerifyHash { get; init; } = true;
}
