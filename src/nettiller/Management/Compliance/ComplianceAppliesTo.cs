// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// The devices a rule is meant for. An empty list does not narrow the choice.
/// </summary>
/// <remarks>
/// <para>
/// A device is chosen when it passes every list that is not empty and is not excluded. Roles, sites and tags are read from the inventory attributes <c>role</c>, <c>site</c> and <c>tags</c>, spelled exactly so;
/// <c>tags</c> holds several values separated by commas. Device types and attribute values are compared ignoring case, device keys exactly.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public sealed class ComplianceAppliesTo
{
	/// <summary>The inventory attribute that holds the role of a device.</summary>
	public const string ROLE_ATTRIBUTE = "role";

	/// <summary>The inventory attribute that holds the site of a device.</summary>
	public const string SITE_ATTRIBUTE = "site";

	/// <summary>The inventory attribute that holds the tags of a device, separated by commas.</summary>
	public const string TAGS_ATTRIBUTE = "tags";

	internal ComplianceAppliesTo()
	{
	}

	/// <summary>Gets the device types the rule is meant for.</summary>
	public IReadOnlyList<string> DeviceTypes { get; internal init; } = [];

	/// <summary>Gets the roles the rule is meant for.</summary>
	public IReadOnlyList<string> Roles { get; internal init; } = [];

	/// <summary>Gets the sites the rule is meant for.</summary>
	public IReadOnlyList<string> Sites { get; internal init; } = [];

	/// <summary>Gets the tags of which a device needs one for the rule to apply.</summary>
	public IReadOnlyList<string> Tags { get; internal init; } = [];

	/// <summary>Gets the device keys of the devices the rule leaves out.</summary>
	public IReadOnlyList<string> ExcludedDevices { get; internal init; } = [];

	/// <summary>Tests whether a rule with these lists is meant for a device.</summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="deviceKey">The device key.</param>
	/// <param name="attributes">The inventory attributes of the device.</param>
	/// <returns><see langword="true"/> when the device passes every list that is not empty and is not excluded.</returns>
	internal bool Selects(string deviceType, string deviceKey, IReadOnlyDictionary<string, string> attributes) =>
		!ExcludedDevices.Contains(deviceKey, StringComparer.Ordinal)
		&& (DeviceTypes.Count == 0 || DeviceTypes.Contains(deviceType, StringComparer.OrdinalIgnoreCase))
		&& HasOneOf(attributes, ROLE_ATTRIBUTE, Roles)
		&& HasOneOf(attributes, SITE_ATTRIBUTE, Sites)
		&& HasATag(attributes);

	private static bool HasOneOf(IReadOnlyDictionary<string, string> attributes, string name, IReadOnlyList<string> wanted) =>
		wanted.Count == 0 || (attributes.TryGetValue(name, out string? value) && wanted.Contains(value, StringComparer.OrdinalIgnoreCase));

	private bool HasATag(IReadOnlyDictionary<string, string> attributes) =>
		Tags.Count == 0
		|| (attributes.TryGetValue(TAGS_ATTRIBUTE, out string? value)
			&& value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Any(tag => Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)));
}
