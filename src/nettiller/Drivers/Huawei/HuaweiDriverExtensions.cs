// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Huawei;

/// <summary>
/// The verbs of the Huawei package on the drivers scope of the NetTiller builder: the verbs that add and remove the driver of Huawei VRP, the driver of Huawei VRPv8, and both together.
/// </summary>
/// <remarks>
/// <para>
/// <strong>Experimental</strong> — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
/// </para>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver of VRP serves the platform <c>huawei</c> and its alias <c>huawei_vrp</c>, over SSH and over Telnet;
/// the driver of VRPv8 serves <c>huawei_vrpv8</c>, over SSH only. Neither is part of <c>AddNetTiller()</c>, so a host that talks to a Huawei device adds them here or through the umbrella package (<c>AddDefaultDrivers</c>). A driver carries what belongs to its
/// platform: the detection fingerprint and the port-state profile are part of its description. The two platforms share one port-state profile and one config family: the verbs that add a driver also put in force the configuration rules of the vendor (the two rules of
/// the VRP config family: the comment with the time of the last change or save, and the line that holds only a time stamp). The drivers have no setting a host could change, so the package has no update verb. The rows that mask the secrets of a VRP configuration are
/// built into NetTiller.Core: they are in force whether or not a driver is registered, and they belong to the package of none of the verbs.
/// </para>
/// <para>
/// The templates of both platforms are one pack, served by the verbs of <see cref="HuaweiTemplateExtensions"/>: the platform <c>huawei_vrpv8</c> has none of its own and falls back to those of <c>huawei_vrp</c>.
/// </para>
/// </remarks>
public static class HuaweiDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.Huawei";

	/// <summary>
	/// The group of the drivers. The verbs of the drivers scope that remove a driver, <c>Remove(key)</c> and <c>RemoveGroup</c>, take the drivers out but NOT the two VRP family rules, which only <see cref="RemoveHuaweiDrivers"/> withdraws. This is a documented limitation: a
	/// device type then resolves to every family and still drops the VRP lines.
	/// </summary>
	internal const string GROUP = "Huawei";

	// One object for every call: adding a driver again is recognized as the same item and changes nothing. The factory makes a new driver for every session.
	private static readonly DriverDefinition _vrp = new(GROUP, HuaweiPlatform.Descriptor, static _ => new HuaweiDriver());

	private static readonly DriverDefinition _vrpv8 = new(GROUP, HuaweiVrpv8Platform.Descriptor, static _ => new HuaweiVrpv8Driver());

	/// <summary>Adds the driver of Huawei VRP to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <strong>Experimental</strong> — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
	/// </para>
	/// <para>
	/// The driver is added under the keys <c>huawei</c> and <c>huawei_vrp</c> and the owner of this package, in the group <c>Huawei</c>. Adding it again changes nothing. A driver of another owner under one of the keys is a problem: the driver is not added, the configuration rules are still put in force, and the problem fails start-up validation. The configuration
	/// rules of the vendor are put in force for the container, whatever the number of calls, and put back when a driver is added again after <see cref="RemoveHuaweiDrivers"/>.
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddHuaweiDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _vrp);
		return PutRulesInForce(drivers);
	}

	/// <summary>Removes the driver of Huawei VRP from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with its alias and with everything that hangs on it, whoever attached it. The configuration rules of the vendor stay in force: the driver of VRPv8 may still need them, so only <see cref="RemoveHuaweiDrivers"/> takes them out. The driver of VRPv8
	/// falls back to the templates of the platform <c>huawei_vrp</c>, which is a name (an alias) of the driver that is removed here, and the registry drops, for good, a fallback that names a name or an alias of a removed driver: after
	/// this verb alone, a device of the VRPv8 driver has no templates from the pack, and adding the driver of VRP again does not give the fallback back. The result depends on how the drivers were added: <see cref="AddHuaweiVrpv8Driver"/> alone
	/// keeps the fallback, while <see cref="AddHuaweiDrivers"/> followed by this verb does not. A host that does not hold the driver gets information and nothing changes.
	/// </remarks>
	public static IDriversBuilder RemoveHuaweiDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Remove(OWNER, HuaweiPlatform.Descriptor.Name);
	}

	/// <summary>Adds the driver of Huawei VRPv8 to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <strong>Experimental</strong> — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
	/// </para>
	/// <para>
	/// The driver is added under the key <c>huawei_vrpv8</c> and the owner of this package, in the group <c>Huawei</c>. Adding it again changes nothing. A driver of another owner under the key is a problem: the driver is not added, the configuration rules are still put in force, and the problem fails start-up validation. The configuration rules of the vendor are put
	/// in force as <see cref="AddHuaweiDriver"/> puts them, because the platform has the config family that stands for every family.
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddHuaweiVrpv8Driver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _vrpv8);
		return PutRulesInForce(drivers);
	}

	/// <summary>Removes the driver of Huawei VRPv8 from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it. The configuration rules of the vendor stay in force: the driver of VRP may still need them, so only <see cref="RemoveHuaweiDrivers"/> takes them out. A host that does not hold the driver gets
	/// information and nothing changes.
	/// </remarks>
	public static IDriversBuilder RemoveHuaweiVrpv8Driver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.Remove(OWNER, HuaweiVrpv8Platform.Descriptor.Name);
	}

	/// <summary>Adds both Huawei drivers to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// <strong>Experimental</strong> — the commands and the expected device output come from documentation and scripted simulators and have not been verified on a real device.
	/// </para>
	/// <para>
	/// The same as <see cref="AddHuaweiDriver"/> followed by <see cref="AddHuaweiVrpv8Driver"/>.
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddHuaweiDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.AddHuaweiDriver().AddHuaweiVrpv8Driver();
	}

	/// <summary>Removes both Huawei drivers from the drivers scope and takes the configuration rules of the vendor out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The drivers go with everything that hangs on them, whoever attached it, and so do the two configuration rules that the add verbs put in force: they are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a rule of the host for
	/// another family or pattern stay. Two packages that add the same family and pattern share one rule, and the removal by either takes it out. A host that does not hold a driver gets information for it and nothing changes. The normalizer of a container that was resolved before
	/// the call does not see the change. Only this verb withdraws the rules: the verbs that remove one driver, and the verbs of the drivers scope that remove a driver by key or by group, leave them in force. What stays behind is not part of the description: the redaction rows
	/// of VRP are built into NetTiller.Core and stay in force whether or not a driver is registered, so this verb does not withdraw them.
	/// </remarks>
	public static IDriversBuilder RemoveHuaweiDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.RemoveHuaweiDriver().RemoveHuaweiVrpv8Driver();
		_ = drivers.ConfigureConfigRules(static rules => _ = HuaweiConfigData.RemoveRules(rules));
		return drivers;
	}

	/// <summary>Puts the configuration rules of the vendor in force, on every call: after the removal of the drivers this puts them back; while they are in force it changes nothing and writes nothing.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	private static IDriversBuilder PutRulesInForce(IDriversBuilder drivers)
	{
		_ = drivers.ConfigureConfigRules(static rules => _ = HuaweiConfigData.AddRules(rules));
		return drivers;
	}
}
