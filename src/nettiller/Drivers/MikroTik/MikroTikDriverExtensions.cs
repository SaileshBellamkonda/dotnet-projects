// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// The verbs of the MikroTik package on the drivers scope of the NetTiller builder: the verb that adds the driver of MikroTik RouterOS 7 and the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver serves the platform <c>mikrotik_routeros</c> and no alias; it is not part of
/// <c>AddNetTiller()</c>, so a host that talks to a MikroTik router adds it here or through the umbrella package (<c>AddDefaultDrivers</c>). The driver carries what belongs to its platform: the detection fingerprint and the port-state profile are part of its
/// description, and the verb that adds it also puts in force the configuration rules of the platform (its config family and the volatile export header), which the verb that removes it takes out again. The driver has no setting a host could change,
/// so the package has no update verb.
/// </para>
/// </remarks>
public static class MikroTikDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.MikroTik";

	/// <summary>
	/// The group of the driver. The verbs of the drivers scope that remove a driver, <c>Remove(key)</c> and <c>RemoveGroup</c>, take the driver out but NOT the two RouterOS family rules, which only <see cref="RemoveMikroTikDriver"/> withdraws. This is a documented
	/// limitation: the device type then resolves to every family and still drops the RouterOS export headers.
	/// </summary>
	internal const string GROUP = "MikroTik";

	// One object for every call: adding the driver again is recognized as the same item and changes nothing.
	private static readonly DriverDefinition _definition = new(GROUP, MikroTikPlatform.Descriptor, static _ => new MikroTikDriver());

	/// <summary>Adds the MikroTik driver to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>mikrotik_routeros</c> and the owner of this package, in the group <c>MikroTik</c>. Adding it again changes nothing. A driver of another owner under the same key is a problem: the driver is not added, the configuration rules are still put in force, and the problem fails start-up validation.
	/// The configuration rules of the platform (the two export-header rules of the RouterOS config family) are put in force for the container, whatever the number of calls, and put back when the driver is added again after <see cref="RemoveMikroTikDriver"/>.
	/// </remarks>
	public static IDriversBuilder AddMikroTikDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _definition);

		// The one mechanism for the rules, on every call: after the removal of the driver this puts them back; while they are in force it changes nothing and writes nothing.
		_ = drivers.ConfigureConfigRules(static rules => _ = MikroTikConfigData.AddRules(rules));
		return drivers;
	}

	/// <summary>Removes the MikroTik driver from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it, and so do the two configuration rules that the add verb put in force: they are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a rule of the
	/// host for another family or pattern stay. Two packages that add the same family and pattern share one rule, and the removal by either takes it out. A host that does not hold the driver gets information and nothing changes (one finding for the driver and
	/// one for each rule). The normalizer of a container that was resolved before the call does not see the change. Only this verb withdraws the rules: the verbs of the drivers scope that remove a driver by key or by group take out the driver and leave them in force.
	/// </remarks>
	public static IDriversBuilder RemoveMikroTikDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, MikroTikPlatform.Descriptor.Name);
		_ = drivers.ConfigureConfigRules(static rules => _ = MikroTikConfigData.RemoveRules(rules));
		return drivers;
	}
}
