// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The results of one rule pack for the configuration of one device.
/// </summary>
public sealed record ComplianceDeviceReport
{
	/// <summary>Gets the archive key of the device.</summary>
	public required string DeviceKey { get; init; }

	/// <summary>Gets the name of the device, or <see langword="null"/>.</summary>
	public string? Name { get; init; }

	/// <summary>Gets the device type of the configuration.</summary>
	public string DeviceType { get; init; } = string.Empty;

	/// <summary>Gets the id of the archive version that was checked, or <see langword="null"/> when the entry did not come from an archive.</summary>
	public string? ArchiveVersionId { get; init; }

	/// <summary>
	/// Gets the hash of the configuration, as the archive entry holds it when it is keyed (<c>IsKeyedHash</c>), and an empty string otherwise: a hash without a key
	/// is one of the unredacted text.
	/// </summary>
	public string ConfigHash { get; init; } = string.Empty;

	/// <summary>Gets the identifier of the rule pack.</summary>
	public string PackId { get; init; } = string.Empty;

	/// <summary>Gets the version of the rule pack.</summary>
	public string PackVersion { get; init; } = string.Empty;

	/// <summary>Gets the hash of the bytes of the rule pack.</summary>
	public string PackSha256 { get; init; } = string.Empty;

	/// <summary>Gets the inventory attributes that the rules read: <c>role</c>, <c>site</c> and <c>tags</c>, those that the device has.</summary>
	public IReadOnlyDictionary<string, string> Attributes { get; init; } = new Dictionary<string, string>(StringComparer.Ordinal);

	/// <summary>Gets how many results of each kind the device has.</summary>
	public ComplianceCounts Counts => ComplianceCounts.Of(Results);

	/// <summary>Gets one result for each rule of the pack, in the order of the pack.</summary>
	public required IReadOnlyList<ComplianceRuleResult> Results { get; init; }
}
