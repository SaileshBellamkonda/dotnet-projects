// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The default groups of the configuration rules: the built-in volatile-line rules and the built-in redaction rules, both put in force by the first <c>AddNetTiller</c> of a service collection.
/// </summary>
/// <remarks>
/// <para>
/// Both groups belong to the whole container, because the rules are shared by every credential domain, and each is put in force with the add verb of its scope, so the catalog lists it under the owner of NetTiller.Core
/// (<see cref="ConfigBuilderExtensions.AddBuiltInVolatileLineRules"/>, <see cref="ConfigBuilderExtensions.AddBuiltInRedactionRules"/>, which only records).
/// </para>
/// <para>
/// The volatile-line group can be removed by <c>RemoveDefaults</c> (its remover calls <see cref="ConfigBuilderExtensions.RemoveBuiltInVolatileLineRules"/>). The redaction group has no remover and no verb removes it: it is a security group, and the group is
/// only the record in the catalog that the built-in redaction rules are in force.
/// </para>
/// </remarks>
internal static class ConfigDefaultGroups
{
	/// <summary>The name of the group of the built-in volatile-line rules.</summary>
	internal const string BUILT_IN_VOLATILE_LINE_RULES = "built-in-volatile-line-rules";

	/// <summary>The name of the group of the built-in redaction rules.</summary>
	internal const string BUILT_IN_REDACTION_RULES = "built-in-redaction-rules";

	/// <summary>Gets the group of the built-in volatile-line rules, which <c>RemoveDefaults</c> removes.</summary>
	/// <value>The group; it has a remover.</value>
	internal static DefaultGroup BuiltInVolatileLineRules { get; } = new(
		BUILT_IN_VOLATILE_LINE_RULES,
		FeatureScope.Container,
		static builder => _ = builder.ConfigureConfigRules(static rules => rules.AddBuiltInVolatileLineRules()),
		static builder => _ = builder.ConfigureConfigRules(static rules => rules.RemoveBuiltInVolatileLineRules()));

	/// <summary>Gets the group of the built-in redaction rules, which <c>RemoveDefaults</c> leaves alone.</summary>
	/// <value>The group; it has no remover.</value>
	internal static DefaultGroup BuiltInRedactionRules { get; } = new(
		BUILT_IN_REDACTION_RULES,
		FeatureScope.Container,
		static builder => _ = builder.ConfigureConfigRules(static rules => rules.AddBuiltInRedactionRules()));
}
