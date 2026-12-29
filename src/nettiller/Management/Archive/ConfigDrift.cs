// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The drift of one configuration of one device from its baseline.
/// </summary>
/// <remarks>
/// The baseline is the old side of the hunks and the latest captured version the new side: a removed line is in the baseline only, an added line in the latest
/// version only. Every line of a hunk is redacted text. Redaction is best effort, so treat a drift as sensitive as the archive.
/// </remarks>
public sealed record ConfigDrift
{
	/// <summary>Gets the archive key of the device.</summary>
	/// <value>The key that the versions are kept under.</value>
	public required string DeviceKey { get; init; }

	/// <summary>Gets which configuration was compared.</summary>
	/// <value>The <see cref="ConfigSource"/> of the versions.</value>
	public required ConfigSource Source { get; init; }

	/// <summary>Gets what the comparison found.</summary>
	/// <value>The status.</value>
	public required ConfigDriftStatus Status { get; init; }

	/// <summary>Gets the name of the device.</summary>
	/// <value>The name in the latest version, or <see langword="null"/>.</value>
	public string? Name { get; init; }

	/// <summary>Gets the device type of the latest version.</summary>
	/// <value>The device type, or <see langword="null"/> when there is no version.</value>
	public string? DeviceType { get; init; }

	/// <summary>Gets the id of the latest version.</summary>
	/// <value>The version id, or <see langword="null"/> when there is no version.</value>
	public string? CurrentVersionId { get; init; }

	/// <summary>Gets the id of the version that was compared with.</summary>
	/// <value>The version id, or <see langword="null"/> when the baseline is an intended configuration or there is none.</value>
	public string? BaselineVersionId { get; init; }

	/// <summary>Gets how many lines the latest version has that the baseline has not.</summary>
	/// <value>The count over the whole comparison, also when the hunks were capped.</value>
	public int AddedCount { get; init; }

	/// <summary>Gets how many lines the baseline has that the latest version has not.</summary>
	/// <value>The count over the whole comparison, also when the hunks were capped.</value>
	public int RemovedCount { get; init; }

	/// <summary>Gets the changed parts with their context lines.</summary>
	/// <value>At most <see cref="ConfigArchiveOptions.MaxDriftHunks"/> hunks with <see cref="ConfigArchiveOptions.MaxDriftLines"/> lines in all.</value>
	public IReadOnlyList<ConfigDiffHunk> Hunks { get; init; } = [];

	/// <summary>Gets whether hunks or lines were left out to stay below the caps.</summary>
	/// <value><see langword="true"/> when <see cref="Hunks"/> is not the whole comparison.</value>
	public bool IsTruncated { get; init; }
}
