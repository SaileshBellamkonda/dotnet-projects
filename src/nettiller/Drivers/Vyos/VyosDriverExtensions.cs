// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Vyos;

/// <summary>
/// The verbs of the Vyos package on the drivers scope of the NetTiller builder: the verb that adds the driver of VyOS and the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver serves the platform <c>vyos</c> and its aliases <c>vyatta_vyos</c> and <c>brocade_vyos</c>, over SSH only; it is not part of
/// <c>AddNetTiller()</c>, so a host that talks to a VyOS router adds it here or through the umbrella package (<c>AddDefaultDrivers</c>). The driver carries what belongs to its platform: the detection fingerprints and the port-state profile are part of its
/// description, so the verb that adds it puts them in force and the verb that removes it takes them out again. The verb that adds it also gives the two aliases the config family that stands for every family (see <see cref="VyosConfigData"/>), which the verb that removes
/// it leaves in force. The driver has no setting a host could change, so the package has no update verb. The rows that mask the secrets of a VyOS configuration are built into NetTiller.Core: they are in force whether or not the driver is registered.
/// </para>
/// <para>
/// The templates of the three names are one pack, served by the verbs of <see cref="VyosTemplateExtensions"/>.
/// </para>
/// </remarks>
public static class VyosDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.Vyos";

	/// <summary>The group of the driver, which the group verb of the drivers scope removes it by.</summary>
	internal const string GROUP = "Vyos";

	// One object for every call: adding the driver again is recognized as the same item and changes nothing.
	private static readonly DriverDefinition _definition = new(GROUP, VyosPlatform.Descriptor, static _ => new VyosDriver());

	/// <summary>Adds the VyOS driver to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the keys <c>vyos</c>, <c>vyatta_vyos</c> and <c>brocade_vyos</c> and the owner of this package, in the group <c>Vyos</c>. Adding it again changes nothing. A driver of another owner under one of the keys is a problem: the driver is not added, the two aliases are still switched, and the problem fails start-up validation.
	/// The two aliases are switched to the config family that stands for every family, whatever the number of calls.
	/// </remarks>
	public static IDriversBuilder AddVyosDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _definition);
		return drivers.ConfigureConfigRules(static rules => _ = VyosConfigData.AddSwitches(rules));
	}

	/// <summary>Removes the VyOS driver from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with its two aliases and with everything that hangs on it, whoever attached it: its detection fingerprints and its port-state profile are part of its description, and the templates of the three names stop being served, because the engine
	/// serves a pack only while a driver that reads it is registered. The two config family switches of the aliases stay in force, because the configuration-rules scope has no verb that takes a switch out; they give the aliases what a device type that no platform names gets
	/// anyway. A host that does not hold the driver gets information and nothing changes.
	/// </remarks>
	public static IDriversBuilder RemoveVyosDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Remove(OWNER, VyosPlatform.Descriptor.Name);
	}
}
