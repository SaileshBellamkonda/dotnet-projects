// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// The configuration data of VyOS: the two switches that give the aliases of the platform the config family that stands for every family, put in force through the public verbs of NetTiller.Core by the verb that adds the driver.
/// </summary>
/// <remarks>
/// <para>
/// The platform <c>vyos</c> declares no config family of its own (<see cref="ConfigFamilyId.None"/>): VyOS has no volatile-line pattern, so only the patterns every platform shares apply to its configuration. Its two aliases <c>vyatta_vyos</c> and
/// <c>brocade_vyos</c> apply the patterns of every family, as they always have, because the family of the platform would change the hash of the configuration snapshots made under those names. The description of a platform has one family for all of its names, so
/// the two aliases are switched by name (<see cref="ConfigBuilderExtensions.AddConfigFamilyName"/>), and a switch of a name is looked at ahead of the family of the platform.
/// </para>
/// <para>
/// The configuration-rules scope has no verb that takes a switch of a name out, so the verb that removes the driver leaves the two switches in force. That changes nothing a host can see: a device type that no platform names applies every family, which is what the two
/// aliases resolve to with the switches. The rows that mask the secrets of a VyOS configuration are built into NetTiller.Core and are not part of the data of this package.
/// </para>
/// </remarks>
internal static class VyosConfigData
{
	/// <summary>The aliases of the platform that apply every config family.</summary>
	internal static readonly string[] EveryFamilyAliases = ["vyatta_vyos", "brocade_vyos"];

	/// <summary>Puts the two switches in force; a switch that is in force already is left as it is.</summary>
	/// <param name="rules">The configuration-rules scope.</param>
	/// <returns>The same <paramref name="rules"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rules"/> is <see langword="null"/>.</exception>
	internal static IConfigRulesBuilder AddSwitches(IConfigRulesBuilder rules)
	{
		ArgumentNullException.ThrowIfNull(rules);

		foreach (string alias in EveryFamilyAliases)
		{
			_ = rules.AddConfigFamilyName(alias, ConfigFamilyId.All);
		}

		return rules;
	}
}
