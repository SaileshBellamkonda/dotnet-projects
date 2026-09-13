// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// The configuration data of Arista EOS: the config family of the platform and the rules that drop the comment lines a device prints with the time of the read, the command that produced the output, and the time and user of the last change of the startup configuration,
/// put in force through the public verbs of NetTiller.Core by the verb that adds the driver and taken out again by the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// The family is named <c>eos</c> and set on the description of the platform (<see cref="PlatformDescriptor.ConfigFamily"/>), so the normalizer of a container that holds the driver applies the rules of the family to the configuration of the platform. The three rules are
/// the header comment with the time of the read, the header comment that repeats the command, and the comment with the time and user of the last change of the startup configuration. Each of them differs from read to read of an unchanged device, so a hash that is to tell
/// configurations apart drops them. The patterns carry the inline option for letter case because a rule of a family is compiled without it.
/// </para>
/// <para>
/// The verb that adds the driver puts the rules in force with <see cref="AddRules"/> on every call: that puts them back when a host removed the driver and adds it again, and changes nothing and writes nothing while they are in force. The verb that removes the driver
/// takes them out with <see cref="RemoveRules"/>. The package has no default group: one call of each, from the verbs, is the whole mechanism. The rows that mask the secrets of an EOS configuration stay in NetTiller.Core: they are not part of the data of this package.
/// </para>
/// </remarks>
internal static class AristaConfigData
{
	/// <summary>The name of the config family of the platform.</summary>
	internal const string FAMILY_NAME = "eos";

	/// <summary>The pattern of the header comment with the time of the read.</summary>
	internal const string TIME_HEADER_PATTERN = @"(?i)^\s*!\s*Time:.*$";

	/// <summary>The pattern of the header comment that repeats the command that produced the output.</summary>
	internal const string COMMAND_HEADER_PATTERN = @"(?i)^\s*!\s*Command:.*$";

	/// <summary>The pattern of the comment with the time and user of the last change of the startup configuration.</summary>
	internal const string STARTUP_CONFIG_MODIFIED_PATTERN = @"(?i)^\s*!\s*Startup-config last modified at\b.*$";

	/// <summary>Gets the config family of the platform.</summary>
	/// <value>The family named <see cref="FAMILY_NAME"/>.</value>
	internal static ConfigFamilyId Family { get; } = ConfigFamilyId.FromName(FAMILY_NAME);

	/// <summary>Gets the rule for the header comment with the time of the read.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule TimeHeaderRule { get; } = new(
		Family,
		TIME_HEADER_PATTERN,
		"EOS prints the time of the read in a header comment; it differs on every read. Pinned by repository tests; no vendor document was found.");

	/// <summary>Gets the rule for the header comment that repeats the command.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule CommandHeaderRule { get; } = new(
		Family,
		COMMAND_HEADER_PATTERN,
		"EOS prints a header comment that repeats the command that produced the output.");

	/// <summary>Gets the rule for the comment with the time and user of the last change of the startup configuration.</summary>
	/// <value>The rule; it is a static property, so that every call adds the same rule.</value>
	internal static FamilyVolatileLineRule StartupConfigModifiedRule { get; } = new(
		Family,
		STARTUP_CONFIG_MODIFIED_PATTERN,
		"EOS prints a comment with the time and user of the last change to the startup configuration.");

	/// <summary>Puts the three rules of the platform in force; a rule that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	internal static IConfigRulesBuilder AddRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.AddFamilyVolatileLineRule(TimeHeaderRule).AddFamilyVolatileLineRule(CommandHeaderRule).AddFamilyVolatileLineRule(StartupConfigModifiedRule);
	}

	/// <summary>Takes the three rules of the platform out, and nothing else: each is found by the key that its addition was recorded under, so a built-in pattern, a rule of another package and a rule of the family with another pattern stay.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	internal static IConfigRulesBuilder RemoveRules(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		return rules.RemoveFamilyVolatileLineRule(TimeHeaderRule).RemoveFamilyVolatileLineRule(CommandHeaderRule).RemoveFamilyVolatileLineRule(StartupConfigModifiedRule);
	}
}
