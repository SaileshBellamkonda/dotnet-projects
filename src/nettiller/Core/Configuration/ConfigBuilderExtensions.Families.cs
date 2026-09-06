// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <content>
/// The verbs with which a package contributes the configuration data of its own platforms: the switches that send a device type name to a config family, and the volatile-line rules of a family.
/// </content>
public static partial class ConfigBuilderExtensions
{
	/// <summary>The message of a switch whose device type name or prefix is empty or white space; the value is not repeated.</summary>
	internal const string BLANK_SWITCH_MESSAGE = "A config family switch needs a device type name or a prefix, and the value is empty or white space.";

	/// <summary>The message of the problem that a switch records when its name or prefix was switched to another family before; the first switch stays.</summary>
	internal const string SWITCH_TAKEN_MESSAGE = "A device type name or a prefix of names was switched to a config family already, and this call names another family, so it changed nothing.";

	/// <summary>The message of a family volatile-line rule whose family is the one that applies to every device type.</summary>
	internal const string ALL_FAMILY_RULE_MESSAGE = "A family volatile-line rule needs a config family of its own. Add a volatile-line rule without a device type for a rule that applies to every device type.";

	/// <summary>Switches a device type name to a config family: the device type resolves to the family, ahead of the family of the platform it names.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="deviceType">The device type name; it is trimmed of white space and compared ignoring case.</param>
	/// <param name="family">The family the device type resolves to: <see cref="ConfigFamilyId.FromName"/> for a family of the package, or <see cref="ConfigFamilyId.All"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="deviceType"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="deviceType"/> is empty or white space; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// The config family of a device type decides which volatile-line patterns the normalizer of the container applies to its configuration: the built-in patterns of the family and the rules of that family
	/// (<see cref="AddFamilyVolatileLineRule"/>). A device type resolves to the family of a switch of its name first, then to the family that the description of the platform it names declares
	/// (<see cref="PlatformDescriptor.ConfigFamily"/>), then to the family of a switch of a prefix of its name (<see cref="AddConfigFamilyPrefix"/>), and a device type that nothing names applies every family. Use this verb for a device type that no platform
	/// description covers, or for a name whose family is not the one of its platform.
	/// </para>
	/// <para>
	/// A switch is identified by its name. The first switch of a name is the one that is kept: a call that names the same family changes nothing, and a call that names another family changes nothing and records a problem, so that two packages that
	/// disagree are told. The switches are shared by every credential domain, as the other rules are; see <see cref="ConfigBuilderExtensions"/>. The normalizer is created when it is first resolved, so a call made after that is not seen by it. Switching a name changes the hash
	/// of that device type, once, the first time a configuration is read again.
	/// </para>
	/// <para>
	/// <see cref="ConfigFamilyId.All"/> is accepted, because the name rules of the library switch two aliases to it (<see cref="ConfigFamilyTable"/>) and a package that takes over a platform that has such an alias has to be able to say the same: a name that is switched to it
	/// gets what a device type that nothing names gets (the patterns and the family rules of every family), and not the rules of one family.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddConfigFamilyName(this IConfigRulesBuilder builder, string deviceType, ConfigFamilyId family) =>
		AddFamilySwitch(builder, deviceType, family, isPrefix: false, nameof(deviceType));

	/// <summary>Switches every device type name that starts with a prefix, and names no platform, to a config family.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="prefix">The prefix; it is trimmed of white space and compared ignoring case.</param>
	/// <param name="family">The family the device types resolve to: <see cref="ConfigFamilyId.FromName"/> for a family of the package, or <see cref="ConfigFamilyId.All"/>.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="prefix"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="prefix"/> is empty or white space; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// A device type with a suffix that no platform has (the name of a platform and a protocol, or a lab name) is a name like any other, and applies every family. A prefix switch gives such names the family of the platform they start with. It applies only when no name switch
	/// (<see cref="AddConfigFamilyName"/>) and no platform has the device type, and ahead of the prefix rules of the library; of two prefixes that a name starts with, the one that was added first decides.
	/// </para>
	/// <para>
	/// A prefix is identified by its text. The first switch of a prefix is the one that is kept: a call that names the same family changes nothing, and a call that names another family changes nothing and records a problem. See <see cref="AddConfigFamilyName"/> for the rest,
	/// including <see cref="ConfigFamilyId.All"/>, which is accepted for a prefix as for a name.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddConfigFamilyPrefix(this IConfigRulesBuilder builder, string prefix, ConfigFamilyId family) =>
		AddFamilySwitch(builder, prefix, family, isPrefix: true, nameof(prefix));

	/// <summary>Adds a volatile-line rule of a config family: a line that the configuration hash leaves out for every device type of the family.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The family of <paramref name="rule"/> is <see cref="ConfigFamilyId.All"/>, or its pattern is null, empty, white space, longer than 1024 characters, not a regular expression, or not runnable on the linear-time engine; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// The rule applies to a device type that resolves to the family of the rule, and to a device type that resolves to <see cref="ConfigFamilyId.All"/>, as a built-in pattern of a family does: a device type that nothing names has always applied the patterns
	/// of every family. A rule whose family is <see cref="ConfigFamilyId.All"/> is refused because it would apply to every
	/// device type, and <see cref="AddVolatileLineRule"/> is the verb for that. A device type of another family is left as
	/// it was. The pattern is held to the rules of <see cref="AddVolatileLineRule"/>, and the rule is identified by its
	/// family and its pattern, whatever its evidence. The text of the snapshot is not normalized and still holds the line.
	/// </para>
	/// <para>
	/// The rules are shared by every credential domain and are additive, as the other rules are: they come on top of the
	/// built-in patterns, and <see cref="RemoveBuiltInVolatileLineRules"/> leaves them in force;
	/// <see cref="RemoveFamilyVolatileLineRule"/> takes one out. See <see cref="ConfigBuilderExtensions"/>.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder AddFamilyVolatileLineRule(this IConfigRulesBuilder builder, FamilyVolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		if (rule.Family == ConfigFamilyId.All)
		{
			throw new ArgumentException(ALL_FAMILY_RULE_MESSAGE, nameof(rule));
		}

		CheckPattern(rule.Pattern, nameof(rule));
		CheckRunsInLinearTime(rule.Pattern, nameof(rule));

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, FamilyVolatileRuleKey(rule), FeatureScope.Container))
		{
			ConfigRuleRegistry.For(builder.Services).AddFamilyVolatile(rule);
		}

		return builder;
	}

	/// <summary>Removes a volatile-line rule of a config family that was added with <see cref="AddFamilyVolatileLineRule"/>.</summary>
	/// <param name="builder">The configuration-rules scope builder.</param>
	/// <param name="rule">The rule to remove; it is found by its family and its pattern, whatever its evidence says.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="rule"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The family of <paramref name="rule"/> is <see cref="ConfigFamilyId.All"/>, or its pattern is null, empty, white space or longer than 1024 characters; the message is fixed text.</exception>
	/// <remarks>
	/// <para>
	/// The rule is found as <see cref="AddFamilyVolatileLineRule"/> records it: by the key that the feature log holds for it, a fingerprint of its family and its pattern, so the verb takes out that rule and no other. It never matches a pattern against the
	/// rules that are in force, so it cannot take out a built-in pattern (<see cref="RemoveBuiltInVolatileLineRules"/> removes those), a rule of another family, a rule of the same family with another pattern, or a switch of a name or a prefix. The pattern
	/// is not compiled again: a rule that could never have been added is simply not found.
	/// </para>
	/// <para>
	/// Removing a rule that is not there is information, not a problem, and changes nothing. A rule is one item whoever asked for it: a rule that two packages added is in force once, because the second call changed nothing, and one removal takes it out for
	/// both. The hash of the device types of the family changes back to what it was before the rule, once, the first time it is read again, and the normalizer of a container that was resolved already does not see the change. See <see cref="ConfigBuilderExtensions"/>.
	/// </para>
	/// </remarks>
	public static IConfigRulesBuilder RemoveFamilyVolatileLineRule(this IConfigRulesBuilder builder, FamilyVolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(rule);

		if (rule.Family == ConfigFamilyId.All)
		{
			throw new ArgumentException(ALL_FAMILY_RULE_MESSAGE, nameof(rule));
		}

		CheckPattern(rule.Pattern, nameof(rule));

		_ = ConfigRuleRegistry.For(builder.Services).RemoveFamilyVolatile(rule);
		_ = FeatureOperations.Remove(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, FamilyVolatileRuleKey(rule), FeatureScope.Container);
		return builder;
	}

	/// <summary>Gets the key under which a family volatile-line rule is recorded in the feature log.</summary>
	/// <param name="rule">The rule.</param>
	/// <returns><c>family-volatile-line.</c> and a fingerprint of the family and the pattern, which holds neither.</returns>
	internal static string FamilyVolatileRuleKey(FamilyVolatileLineRule rule)
	{
		ArgumentNullException.ThrowIfNull(rule);

		return "family-volatile-line." + Fingerprint($"{rule.Family.Name}\n{rule.Pattern}");
	}

	/// <summary>Gets the key under which the switch of a device type name, or of a prefix, is recorded in the feature log.</summary>
	/// <param name="value">The name or the prefix, trimmed of white space.</param>
	/// <param name="isPrefix"><see langword="true"/> for a prefix.</param>
	/// <returns><c>family-name.</c> or <c>family-prefix.</c> and a fingerprint of the value, which does not hold it.</returns>
	internal static string FamilySwitchKey(string value, bool isPrefix)
	{
		ArgumentNullException.ThrowIfNull(value);

		return (isPrefix ? "family-prefix." : "family-name.") + Fingerprint(value.ToUpperInvariant());
	}

	private static IConfigRulesBuilder AddFamilySwitch(IConfigRulesBuilder builder, string value, ConfigFamilyId family, bool isPrefix, string paramName)
	{
		ArgumentNullException.ThrowIfNull(builder);
		ArgumentNullException.ThrowIfNull(value, paramName);

		string trimmed = value.Trim();
		if (trimmed.Length == 0)
		{
			throw new ArgumentException(BLANK_SWITCH_MESSAGE, paramName);
		}

		ConfigRuleRegistry registry = ConfigRuleRegistry.For(builder.Services);
		string key = FamilySwitchKey(trimmed, isPrefix);
		if (registry.TryGetFamilySwitch(trimmed, isPrefix, out ConfigFamilyId existing) && existing != family)
		{
			FeatureOperations.ReportProblem(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, key, SWITCH_TAKEN_MESSAGE);
			return builder;
		}

		if (FeatureOperations.Add(builder, FeatureOwners.CORE, FeatureSeams.CONFIG_RULE, key, FeatureScope.Container))
		{
			registry.AddFamilySwitch(trimmed, isPrefix, family);
		}

		return builder;
	}
}
