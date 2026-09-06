// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The outcome of an SCP transfer.
/// </summary>
/// <remarks>
/// <para>
/// Returned by <see cref="INetTillerClient.TransferFileAsync(DeviceTarget, FileTransferRequest, CancellationToken)"/>. It describes the transfer only and carries no file
/// content. <see cref="Sha256"/> is the digest of the transferred content, in the upper-case hexadecimal form that <c>ConfigHash</c> and the workflow contracts use;
/// <see cref="Verified"/> says the device-side hash matched, and <see cref="Skipped"/> says nothing was moved because the destination already matched.
/// </para>
/// </remarks>
public sealed record FileTransferResult
{
	/// <summary>Gets the number of bytes transferred.</summary>
	/// <value>A byte count.</value>
	public long BytesTransferred { get; init; }

	/// <summary>Gets the SHA-256 of the transferred content.</summary>
	/// <value>An upper-case hexadecimal digest (the convention of the workflow contracts and <c>ConfigHash</c>), or <see langword="null"/>.</value>
	public string? Sha256 { get; init; }

	/// <summary>Gets whether the device-side hash matched.</summary>
	/// <value><see langword="true"/> when verified.</value>
	public bool Verified { get; init; }

	/// <summary>Gets whether the transfer was skipped because the destination already matched.</summary>
	/// <value><see langword="true"/> when skipped.</value>
	public bool Skipped { get; init; }

	/// <summary>Gets the wall-clock time the transfer took.</summary>
	/// <value>A <see cref="TimeSpan"/>.</value>
	public TimeSpan Duration { get; init; }
}
