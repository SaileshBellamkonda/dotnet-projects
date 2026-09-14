// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The configuration data of Juniper Junos: the config family of the platform and the rules that drop the comments a device rewrites on every commit and every change, put in force through the public verbs of NetTiller.Core by the verb that adds the driver
/// and taken out again by the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// The family is named <c>junos</c> and set on the description of the platform (<see cref="PlatformDescriptor.ConfigFamily"/>), so the normalizer of a container that holds the driver applies the rules of the family to the configuration of the platform
/// and of its alias. The two rules are the header comments that a Junos configuration carries: the time and user of the last commit and the time of the last change. Each of them changes with
/// every commit or edit of the device, so a hash that is to tell configurations apart drops them. The patterns carry the inline option for letter case because a rule of a family is compiled without it.
/// </para>
/// <para>
/// The verb that adds the driver puts the rules in force with <see cref="AddRules"/> on every call: that puts them back when a host removed the driver and adds it again, and changes nothing and writes nothing while they are in force. The verb that removes
/// the driver takes them out with <see cref="RemoveRules"/>. The package has no default group: one call of each, from the verbs, is the whole mechanism.
/// </para>
/// </remarks>
internal static class JunosConfigData
{
	/// <summary>The name of the config family of the platform.</summary>
	internal const string FAMILY_NAME = "junos";

	/// <summary>The pattern of the comment with the time and user of the last commit.</summary>
	internal const string LAST_COMMIT_PATTERN = @"(?i)^\s*##\s*Last commit:.*$";

	/// <summary>The pattern of the comment with the time of the last change.</summary>
	internal const string LAST_CHANGED_PATTERN = @"(?i)^\s*##\s*Last changed:.*$";

	/// <summary>Gets the config family of the platform.</summary>
	/// <value>The family named <see cref="FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId Family { get; } = ConfigFamilyId.FromName(FAMILY_NAME);

	/// <summary>Gets the rule for the comment of the last commit.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule LastCommitRule { get; } = new(
		Family,
		LAST_COMMIT_PATTERN,
		"Junos prints a comment with the time and user of the last commit; it changes on every commit.");

	/// <summary>Gets the rule for the comment of the last change.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule LastChangedRule { get; } = new(
		Family,
		LAST_CHANGED_PATTERN,
		"Junos prints a comment with the time of the last change; it changes on every edit.");

	/// <summary>Puts the two rules of the platform in force; a rule that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	internal static IConfigRulesBuilder AddRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.AddFamilyVolatileLineRule(LastCommitRule).AddFamilyVolatileLineRule(LastChangedRule);
	}

	/// <summary>Takes the two rules of the platform out, and nothing else: each is found by the key that its addition was recorded under, so a built-in pattern, a rule of another package and a rule of the family with another pattern stay.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	internal static IConfigRulesBuilder RemoveRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.RemoveFamilyVolatileLineRule(LastCommitRule).RemoveFamilyVolatileLineRule(LastChangedRule);
	}
}
