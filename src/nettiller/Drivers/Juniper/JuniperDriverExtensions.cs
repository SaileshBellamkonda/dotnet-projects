// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Juniper;

/// <summary>
/// The verbs of the Juniper package on the drivers scope of the NetTiller builder: the verbs that add and remove the driver of Juniper Junos, and the verb that changes its settings.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver serves the platform <c>juniper_junos</c> and its alias <c>juniper</c>; it is not
/// part of <c>AddNetTiller()</c>, so a host that talks to a Junos device adds it here or through the umbrella package (<c>AddDefaultDrivers</c>). The driver carries what belongs to its platform: the detection fingerprint and the port-state profile are
/// part of its description, and the verb that adds it also puts in force the configuration rules of the platform (its config family and the two header comments that Junos rewrites on every commit and every change), which the verb that removes it takes out
/// again. The driver has one setting a host can change, whether a failed send is rolled back by itself, which <see cref="UpdateJuniperDriver"/> names. The rows that mask the secrets of a Junos configuration (the data marker, the SNMP community block and the trap group) are built into NetTiller.Core: they are in
/// force whether or not the driver is registered, and they belong to the package of neither verb.
/// </para>
/// </remarks>
public static class JuniperDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.Juniper";

	/// <summary>
	/// The group of the driver. The verbs of the drivers scope that remove a driver, <c>Remove(key)</c> and <c>RemoveGroup</c>, take the driver out but NOT the two Junos family rules, which only <see cref="RemoveJuniperDriver"/> withdraws. This is a documented
	/// limitation: the device type then resolves to every family and still drops the Junos header comments.
	/// </summary>
	internal const string GROUP = "Juniper";

	// One object for every call: adding the driver again is recognized as the same item and changes nothing.
	private static readonly DriverDefinition _definition = new(GROUP, JunosPlatform.Descriptor, static _ => new JuniperJunosDriver());

	/// <summary>Adds the Junos driver to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>juniper_junos</c> and its alias <c>juniper</c> and the owner of this package, in the group <c>Juniper</c>. Adding it again changes nothing. A driver of another owner under the same key is a problem:
	/// the driver is not added, the configuration rules are still put in force, and the problem fails start-up validation. The configuration rules of the platform (the two header-comment rules of the Junos config family) are put in force for the container, whatever the number of calls, and put back when the driver is added again after
	/// <see cref="RemoveJuniperDriver"/>.
	/// </remarks>
	public static IDriversBuilder AddJuniperDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _definition);

		// The one mechanism for the rules, on every call: after the removal of the driver this puts them back; while they are in force it changes nothing and writes nothing.
		_ = drivers.ConfigureConfigRules(static rules => _ = JunosConfigData.AddRules(rules));
		return drivers;
	}

	/// <summary>Removes the Junos driver from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it, and so do the two configuration rules that the add verb put in force: they are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a
	/// rule of the host for another family or pattern stay. Two packages that add the same family and pattern share one rule, and the removal by either takes it out. A host that does not hold the driver gets information and nothing changes (one finding for the
	/// driver and one for each rule). The normalizer of a container that was resolved before the call does not see the change. Only this verb withdraws the rules: the verbs of the drivers scope that remove a driver by key or by group take out the driver and
	/// leave them in force. What stays behind is not part of the description: the redaction rows for the data marker, the SNMP community block and the trap group of Junos are built into NetTiller.Core and stay in force whether or not the driver is registered, so
	/// this verb does not withdraw them.
	/// </remarks>
	public static IDriversBuilder RemoveJuniperDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, JunosPlatform.Descriptor.Name);
		_ = drivers.ConfigureConfigRules(static rules => _ = JunosConfigData.RemoveRules(rules));
		return drivers;
	}

	/// <summary>Changes the settings of the Junos driver, for example whether a failed send is rolled back by itself.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="configure">Receives the options, which start from their defaults, and sets them.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs at once, and the driver is changed in place: everything that hangs on the driver stays, and the driver that the registry creates for each session carries the options. A call replaces what an earlier call set, because the
	/// options start from their defaults each time. A driver that is not in the drivers scope when the verb is called is a start-up problem: add the driver first, with <see cref="AddJuniperDriver"/> or the umbrella package.
	/// </para>
	/// <code>
	/// services.AddNetTiller("NetTiller")
	///     .ConfigureDrivers(static drivers => drivers
	///         .AddJuniperDriver()
	///         .UpdateJuniperDriver(static options => options.AutomaticRollback = false));
	/// </code>
	/// </remarks>
	public static IDriversBuilder UpdateJuniperDriver(this IDriversBuilder drivers, Action<JuniperDriverOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(configure);

		JuniperDriverOptions options = new();
		configure(options);
		bool automaticRollback = options.AutomaticRollback;

		IDriversBuilder updated = drivers.Update(OWNER, JunosPlatform.Descriptor.Name, definition => definition with { Factory = _ => new JuniperJunosDriver { AutomaticRollback = automaticRollback } });
		return options.EnterSequence is { } enterSequence ? updated.UpdateEnterSequence(JunosPlatform.Descriptor.Name, enterSequence) : updated;
	}
}
