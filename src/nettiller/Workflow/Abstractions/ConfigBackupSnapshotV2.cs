// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>
/// Describes one configuration snapshot captured by a backup.
/// </summary>
/// <param name="Source">Which configuration was read.</param>
/// <param name="Sha256">The SHA-256 (upper-case hex) of the normalized configuration, computed before redaction.</param>
/// <remarks>
/// <para>
/// One element of <see cref="ConfigBackupResultV2.Snapshots"/>, created for each source that was read. <see cref="Sha256"/> is computed over the normalized configuration
/// before redaction, so equal hashes mean equal configurations even when <see cref="Text"/> is redacted or truncated. <see cref="Length"/> and <see cref="Truncated"/>
/// describe the redacted text, and <see cref="Text"/> is filled only when the backup was asked to include it (<see cref="ConfigBackupInputV2.IncludeText"/>).
/// </para>
/// </remarks>
public sealed record ConfigBackupSnapshotV2(DeviceConfigSource Source, string Sha256)
{
	/// <summary>
	/// Gets or sets the length of the redacted configuration text, in characters.
	/// </summary>
	/// <value>A length.</value>
	public int Length { get; init; }

	/// <summary>
	/// Gets or sets whether the step truncated the configuration text.
	/// </summary>
	/// <value><see langword="true"/> when <see cref="Text"/> (or the text that would have been kept) was cut.</value>
	public bool Truncated { get; init; }

	/// <summary>
	/// Gets or sets the redacted configuration text.
	/// </summary>
	/// <value>The text when the backup asked to include it, otherwise <see langword="null"/>.</value>
	public string? Text { get; init; }
}
