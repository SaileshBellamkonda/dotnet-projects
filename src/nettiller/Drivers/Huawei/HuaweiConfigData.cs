// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// The configuration data of Huawei VRP: the config family of the platform and the rules that drop the lines a device prints with the time it changed or was read, put in force through the public verbs of NetTiller.Core by the verbs that add the drivers
/// and taken out again by the verb that removes both.
/// </summary>
/// <remarks>
/// <para>
/// The family is named <c>vrp</c> and set on the description of the platform <c>huawei</c> (<see cref="PlatformDescriptor.ConfigFamily"/>), so the normalizer of a container that holds the driver applies the rules of the family to the configuration of the platform. The platform
/// <c>huawei_vrpv8</c> has the family that stands for every family, so it takes the rules of this family along with the others. The two rules are the comment with the time of the last change or save of the configuration, and the line that holds only a time stamp, which VRP
/// prints inside the output. Each of them differs from read to read of an unchanged device, so a hash that is to tell configurations apart drops them. The patterns carry the inline option for letter case because a rule of a family is compiled without it. The expression of the
/// rule for the time stamp follows a published rule that the third-party notice of this package names.
/// </para>
/// <para>
/// The verbs that add a driver put the rules in force with <see cref="AddRules"/> on every call: that puts them back when a host removed the drivers and adds one again, and changes nothing and writes nothing while they are in force. The rules belong to the vendor and not to
/// one of its two drivers, so only the verb that removes both drivers takes them out with <see cref="RemoveRules"/>. The rows that mask the secrets of a VRP configuration stay in NetTiller.Core: they are not part of the data of this package.
/// </para>
/// </remarks>
internal static class HuaweiConfigData
{
	/// <summary>The name of the config family of the platform.</summary>
	internal const string FAMILY_NAME = "vrp";

	/// <summary>The pattern of the comment with the time of the last change or save.</summary>
	internal const string LAST_CONFIGURATION_PATTERN = @"(?i)^\s*!Last configuration was (?:updated|saved) at\b.*$";

	/// <summary>The pattern of the line that holds only a time stamp: a date, a time, optional fractions of a second and an optional offset.</summary>
	internal const string TIMESTAMP_LINE_PATTERN = @"(?i)^\s*\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(?:\.\d{1,3})?\s?(?:[+-]\d{2}:\d{2})?\s*$";

	/// <summary>Gets the config family of the platform.</summary>
	/// <value>The family named <see cref="FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId Family { get; } = ConfigFamilyId.FromName(FAMILY_NAME);

	/// <summary>Gets the rule for the comment with the time of the last change or save.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule LastConfigurationRule { get; } = new(
		Family,
		LAST_CONFIGURATION_PATTERN,
		"VRP prints a comment with the time of the last change or save; it moves with every save.");

	/// <summary>Gets the rule for the line that holds only a time stamp.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule TimestampLineRule { get; } = new(
		Family,
		TIMESTAMP_LINE_PATTERN,
		"VRP prints a time stamp on a line of its own inside the output; it differs on every read. Pinned by repository tests; no vendor document was found.");

	/// <summary>Puts the two rules of the platform in force; a rule that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	internal static IConfigRulesBuilder AddRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.AddFamilyVolatileLineRule(LastConfigurationRule).AddFamilyVolatileLineRule(TimestampLineRule);
	}

	/// <summary>Takes the two rules of the platform out, and nothing else: each is found by the key that its addition was recorded under, so a built-in pattern, a rule of another package and a rule of the family with another pattern stay.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	internal static IConfigRulesBuilder RemoveRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.RemoveFamilyVolatileLineRule(LastConfigurationRule).RemoveFamilyVolatileLineRule(TimestampLineRule);
	}
}
