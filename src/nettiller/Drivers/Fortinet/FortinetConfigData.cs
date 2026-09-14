// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>
/// The configuration data of Fortinet FortiOS: the config family of the platform and the rules that drop the header comments a device prints with the firmware that wrote them, put in force through the public verbs of NetTiller.Core by the verb that adds the
/// driver and taken out again by the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// The family is named <c>fortios</c> and set on the description of the platform (<see cref="PlatformDescriptor.ConfigFamily"/>), so the normalizer of a container that holds the driver applies the rules of the family to the configuration of the platform. The two rules are the header
/// comments that a FortiOS configuration carries: the model, firmware build and user of the read, and the version number of the configuration file. Each of them varies with the firmware and the account that read the configuration, so a hash that is to tell configurations
/// apart drops them. The patterns carry the inline option for letter case because a rule of a family is compiled without it.
/// </para>
/// <para>
/// The verb that adds the driver puts the rules in force with <see cref="AddRules"/> on every call: that puts them back when a host removed the driver and adds it again, and changes nothing and writes nothing while they are in force. The verb that removes
/// the driver takes them out with <see cref="RemoveRules"/>. The package has no default group: one call of each, from the verbs, is the whole mechanism. The rows that mask the secrets of a FortiOS configuration, and the rule for the SNMP community names inside their block, stay
/// in NetTiller.Core: they are not part of the data of this package.
/// </para>
/// </remarks>
internal static class FortinetConfigData
{
	/// <summary>The name of the config family of the platform.</summary>
	internal const string FAMILY_NAME = "fortios";

	/// <summary>The pattern of the header comment with the model, firmware build and user.</summary>
	internal const string CONFIG_VERSION_PATTERN = @"(?i)^\s*#config-version=.*$";

	/// <summary>The pattern of the header comment with the version number of the configuration file.</summary>
	internal const string CONF_FILE_VER_PATTERN = @"(?i)^\s*#conf_file_ver=.*$";

	/// <summary>Gets the config family of the platform.</summary>
	/// <value>The family named <see cref="FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId Family { get; } = ConfigFamilyId.FromName(FAMILY_NAME);

	/// <summary>Gets the rule for the header comment with the model, firmware build and user.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule ConfigVersionRule { get; } = new(
		Family,
		CONFIG_VERSION_PATTERN,
		"FortiOS prints a header comment with model, firmware build and user; it varies with the firmware and the account that read it. Pinned by repository tests; no vendor document was found.");

	/// <summary>Gets the rule for the header comment with the version number of the configuration file.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule ConfFileVerRule { get; } = new(
		Family,
		CONF_FILE_VER_PATTERN,
		"FortiOS prints a configuration file version number in a header comment; it changes with firmware upgrades and restores. Pinned by repository tests; no vendor document was found.");

	/// <summary>Puts the two rules of the platform in force; a rule that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	internal static IConfigRulesBuilder AddRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.AddFamilyVolatileLineRule(ConfigVersionRule).AddFamilyVolatileLineRule(ConfFileVerRule);
	}

	/// <summary>Takes the two rules of the platform out, and nothing else: each is found by the key that its addition was recorded under, so a built-in pattern, a rule of another package and a rule of the family with another pattern stay.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	internal static IConfigRulesBuilder RemoveRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.RemoveFamilyVolatileLineRule(ConfigVersionRule).RemoveFamilyVolatileLineRule(ConfFileVerRule);
	}
}
