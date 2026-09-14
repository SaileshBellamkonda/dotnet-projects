// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// The configuration data of MikroTik RouterOS: the config family of the platform and the rules that drop the lines a router rewrites on every export, put in force through the public verbs of NetTiller.Core by the verb that adds the driver and taken out again by the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// The family is named <c>routeros</c> and set on the description of the platform (<see cref="PlatformDescriptor.ConfigFamily"/>), so the normalizer of a container that holds the driver applies the rules of the family to the configuration of the
/// platform. The two rules are the header comment that a RouterOS export starts with: it holds the date and time of the export and the version of the software, so it differs on every export of an unchanged configuration. The patterns carry the inline
/// option for letter case because a rule of a family is compiled without it.
/// </para>
/// <para>
/// The verb that adds the driver puts the rules in force with <see cref="AddRules"/> on every call: that puts them back when a host removed the driver and adds it again, and changes nothing and writes nothing while they are in force. The verb that removes
/// the driver takes them out with <see cref="RemoveRules"/>. The package has no default group: one call of each, from the verbs, is the whole mechanism.
/// </para>
/// </remarks>
internal static class MikroTikConfigData
{
	/// <summary>The name of the config family of the platform.</summary>
	internal const string FAMILY_NAME = "routeros";

	/// <summary>The pattern of the export header of RouterOS 7: a comment with the year, month and day, the time, then the router software it was made by (captured from a 7.23.8 export).</summary>
	internal const string ISO_DATE_PATTERN = @"(?i)^#[ ]\d{4}-\d{2}-\d{2}[ ]\d{2}:\d{2}:\d{2}[ ]by[ ]RouterOS[ ]\S+$";

	/// <summary>The pattern of the export header of RouterOS 6 as the documentation shows it: a comment with the month name, day, year and time, then the router software it was made by; the whole header line is matched.</summary>
	internal const string SLASH_DATE_PATTERN = @"(?i)^#[ ](?:jan|feb|mar|apr|may|jun|jul|aug|sep|oct|nov|dec)/\d{2}/\d{4}[ ]\d{2}:\d{2}:\d{2}[ ]by[ ]RouterOS[ ]\S+$";

	/// <summary>Gets the config family of the platform.</summary>
	/// <value>The family named <see cref="FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId Family { get; } = ConfigFamilyId.FromName(FAMILY_NAME);

	/// <summary>Gets the rule for the export header of RouterOS 7.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule IsoDateRule { get; } = new(
		Family,
		ISO_DATE_PATTERN,
		"RouterOS 7 prints the export date and time in a header comment (\"# 2026-10-31 06:25:31 by RouterOS 7.23.8\", captured from a 7.23.8 export; the manual shows the same form); it differs on every export.");

	/// <summary>Gets the rule for the export header of RouterOS 6.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule SlashDateRule { get; } = new(
		Family,
		SLASH_DATE_PATTERN,
		"RouterOS 6 prints the export date and time in a header comment, month/day/year (\"# apr/02/1970 17:59:14 by RouterOS 6.22\" in the manual); it differs on every export. Documentation only: not captured.");

	/// <summary>Puts the two rules of the platform in force; a rule that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	internal static IConfigRulesBuilder AddRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.AddFamilyVolatileLineRule(IsoDateRule).AddFamilyVolatileLineRule(SlashDateRule);
	}

	/// <summary>Takes the two rules of the platform out, and nothing else: each is found by the key that its addition was recorded under, so a built-in pattern, a rule of another package and a rule of the family with another pattern stay.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	internal static IConfigRulesBuilder RemoveRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.RemoveFamilyVolatileLineRule(IsoDateRule).RemoveFamilyVolatileLineRule(SlashDateRule);
	}
}
