// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// What a complete and verified recording amounts to.
/// </summary>
/// <remarks>
/// <para>
/// Comparing <see cref="Hash"/> with the hash in the audit event of the recording shows whether someone replaced the
/// recording or computed its chain again.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingSummary
{
	/// <summary>Gets the identifier of the recording.</summary>
	/// <value>The one the header of every part holds, and the target of its audit events.</value>
	public required string RecordingId { get; init; }

	/// <summary>Gets the number of frames.</summary>
	/// <value>Over all parts, without the end frame.</value>
	public required long Frames { get; init; }

	/// <summary>Gets the hash of the end frame.</summary>
	/// <value>The tip of the chain, <see cref="SshRecordingFormat.HASH_LENGTH"/> bytes.</value>
	public required ReadOnlyMemory<byte> Hash { get; init; }
}
