// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// Options of the configuration archive.
/// </summary>
/// <remarks>
/// The Git archive (<see cref="GitConfigArchiveStore"/>) needs Git 2.28 or later on the <c>PATH</c> of the host.
/// </remarks>
public sealed class ConfigArchiveOptions
{
	/// <summary>Gets or sets the key of the hash that is kept with each version.</summary>
	/// <value>
	/// At least <see cref="ConfigHash.MINIMUM_KEY_LENGTH"/> bytes, or empty (the default) for a plain SHA-256. A plain hash of unredacted text lets
	/// anyone who reads the archive test a guess of a weak secret, so set a key.
	/// </value>
	public ReadOnlyMemory<byte> HashKey { get; set; }

	/// <summary>Gets or sets the largest configuration text that one entry may hold.</summary>
	/// <value>
	/// The number of characters (UTF-16 code units). The default is 4 MiB. <see cref="ConfigArchiver"/> refuses a longer configuration before it redacts or
	/// normalizes it, and a store refuses a longer entry.
	/// </value>
	public int MaxTextChars { get; set; } = 4 * 1024 * 1024;

	/// <summary>Gets or sets the most hunks that one drift holds.</summary>
	/// <value>The default is 50. Zero keeps the counts and no hunks.</value>
	public int MaxDriftHunks { get; set; } = 50;

	/// <summary>Gets or sets the most lines that the hunks of one drift hold together, context lines included.</summary>
	/// <value>The default is 500. Zero keeps the counts and no hunks.</value>
	public int MaxDriftLines { get; set; } = 500;

	/// <summary>Gets the device types without a built-in redaction rule that may be archived, each with its own secret line patterns.</summary>
	/// <value>
	/// The patterns by device type, ignoring case. They are applied with <see cref="ConfigRedactor.Redact"/> on top of the redaction of the client, to every
	/// device type that is named here. A device type that <see cref="ConfigArchiver"/> does not list as covered and that is not named here with at least one pattern
	/// that is not blank is refused.
	/// </value>
	public IDictionary<string, IList<string>> UncoveredPlatforms { get; } = new Dictionary<string, IList<string>>(StringComparer.OrdinalIgnoreCase);
}
