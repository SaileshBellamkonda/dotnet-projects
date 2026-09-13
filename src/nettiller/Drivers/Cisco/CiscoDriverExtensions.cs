// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

/// <summary>
/// The verbs of the Cisco package on the drivers scope of the NetTiller builder: the verbs that add and remove the driver of Cisco IOS, of IOS XR, of NX-OS and of the ASA, and the verbs that add and remove the four together.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver of IOS serves the platform <c>cisco_ios</c> and its aliases <c>cisco_xe</c> and <c>cisco_ioswlc</c>, the driver of IOS XR
/// <c>cisco_xr</c>, the driver of NX-OS <c>cisco_nxos</c> and the driver of the ASA <c>cisco_asa</c>; the ASA is reached over SSH only, the others over SSH and over Telnet. None of them is part of <c>AddNetTiller()</c>, so a host that talks to a Cisco device adds them here or
/// through the umbrella package (<c>AddDefaultDrivers</c>). A driver carries what belongs to its platform: the detection fingerprint and the port-state profile are part of its description.
/// </para>
/// <para>
/// The verb that adds a driver also puts in force the configuration data of its family (the rules that drop the lines a device prints with the time it changed, and the switches of the device type names that belong to it), and the verb that adds the IOS driver also adds the command set of
/// the file transfer of the IOS family, which the description of the platform names. The verb that removes a driver takes the rules of its family out, and the command set goes with the driver, as the registry removes a command set with the last driver whose description names it. The switches of the
/// device type names stay: the core has no verb that takes one out. The rows that mask the secrets of a Cisco configuration are built into NetTiller.Core: they are in force whether or not a driver is registered, and they belong to the
/// package of none of the verbs.
/// </para>
/// </remarks>
public static class CiscoDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.Cisco";

	/// <summary>
	/// The group of the drivers. The verbs of the drivers scope that remove a driver, <c>Remove(key)</c> and <c>RemoveGroup</c>, take the drivers out but NOT the rules of their families, which only the verbs of this package withdraw. This is a documented limitation: a
	/// device type then resolves to every family and the rules that are left stay in force, as the rules of any other family do.
	/// </summary>
	internal const string GROUP = "Cisco";

	// One object for every call: adding a driver again is recognized as the same item and changes nothing. The factory makes a new driver for every session.
	private static readonly DriverDefinition _ios = new(GROUP, CiscoIosPlatform.Descriptor, static _ => new CiscoIosDriver());

	private static readonly DriverDefinition _xr = new(GROUP, CiscoXrPlatform.Descriptor, static _ => new CiscoXrDriver());

	private static readonly DriverDefinition _nxos = new(GROUP, CiscoNxosPlatform.Descriptor, static _ => new CiscoNxosDriver());

	private static readonly DriverDefinition _asa = new(GROUP, CiscoAsaPlatform.Descriptor, static _ => new CiscoAsaDriver());

	// One object for every call, as the command set holds no state of a transfer.
	private static readonly CiscoIosFileTransferCommandSet _iosFileTransfer = new();

	/// <summary>Adds the driver of Cisco IOS to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the keys <c>cisco_ios</c>, <c>cisco_xe</c> and <c>cisco_ioswlc</c> and the owner of this package, in the group <c>Cisco</c>. Adding it again changes nothing. A driver of another owner under one of the keys is a problem: the driver is not added, but the command set and the configuration data that the next sentences name still are, and the problem fails start-up validation. The command set of the file transfer is added with it, under the name <c>cisco_ios</c>, as one instance for every call. The configuration data of
	/// the family is put in force for the container, whatever the number of calls, and put back when the driver is added again after <see cref="RemoveCiscoIosDriver"/>.
	/// </remarks>
	public static IDriversBuilder AddCiscoIosDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _ios);
		_ = drivers.AddFileTransferCommandSet(_iosFileTransfer);
		return PutRulesInForce(drivers, CiscoConfigData.IosFamily);
	}

	/// <summary>Removes the driver of Cisco IOS from the drivers scope and takes the rules of its family out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with its aliases and everything that hangs on it, whoever attached it, the command set of the file transfer included. The rules of its family are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a rule of the host for
	/// another family or pattern stay; the switches of the device type names stay. A host that does not hold the driver gets information and nothing changes. The normalizer of a container that was resolved before the call does not see the change.
	/// </remarks>
	public static IDriversBuilder RemoveCiscoIosDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, CiscoIosPlatform.Descriptor.Name);
		return TakeRulesOut(drivers, CiscoConfigData.IosFamily);
	}

	/// <summary>Adds the driver of Cisco IOS XR to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>cisco_xr</c> and the owner of this package, in the group <c>Cisco</c>. Adding it again changes nothing. A driver of another owner under one of the keys is a problem: the driver is not added, the configuration data of the family is still put in force, and the problem fails start-up validation. The configuration data of
	/// the family is put in force for the container, whatever the number of calls, and put back when the driver is added again after <see cref="RemoveCiscoXrDriver"/>.
	/// </remarks>
	public static IDriversBuilder AddCiscoXrDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _xr);
		return PutRulesInForce(drivers, CiscoConfigData.IosXrFamily);
	}

	/// <summary>Removes the driver of Cisco IOS XR from the drivers scope and takes the rules of its family out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it. The rules of its family are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a rule of the host for
	/// another family or pattern stay; the switches of the device type names stay. A host that does not hold the driver gets information and nothing changes. The normalizer of a container that was resolved before the call does not see the change.
	/// </remarks>
	public static IDriversBuilder RemoveCiscoXrDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, CiscoXrPlatform.Descriptor.Name);
		return TakeRulesOut(drivers, CiscoConfigData.IosXrFamily);
	}

	/// <summary>Adds the driver of Cisco NX-OS to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>cisco_nxos</c> and the owner of this package, in the group <c>Cisco</c>. Adding it again changes nothing. A driver of another owner under one of the keys is a problem: the driver is not added, the configuration data of the family is still put in force, and the problem fails start-up validation. The configuration data of
	/// the family is put in force for the container, whatever the number of calls, and put back when the driver is added again after <see cref="RemoveCiscoNxosDriver"/>.
	/// </remarks>
	public static IDriversBuilder AddCiscoNxosDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _nxos);
		return PutRulesInForce(drivers, CiscoConfigData.NxOsFamily);
	}

	/// <summary>Removes the driver of Cisco NX-OS from the drivers scope and takes the rules of its family out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it. The rules of its family are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a rule of the host for
	/// another family or pattern stay; the switches of the device type names stay. A host that does not hold the driver gets information and nothing changes. The normalizer of a container that was resolved before the call does not see the change.
	/// </remarks>
	public static IDriversBuilder RemoveCiscoNxosDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, CiscoNxosPlatform.Descriptor.Name);
		return TakeRulesOut(drivers, CiscoConfigData.NxOsFamily);
	}

	/// <summary>Adds the driver of the Cisco ASA to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>cisco_asa</c> and the owner of this package, in the group <c>Cisco</c>. Adding it again changes nothing. A driver of another owner under one of the keys is a problem: the driver is not added, the configuration data of the family is still put in force, and the problem fails start-up validation. The configuration data of
	/// the family is put in force for the container, whatever the number of calls, and put back when the driver is added again after <see cref="RemoveCiscoAsaDriver"/>.
	/// </remarks>
	public static IDriversBuilder AddCiscoAsaDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _asa);
		return PutRulesInForce(drivers, CiscoConfigData.AsaFamily);
	}

	/// <summary>Removes the driver of the Cisco ASA from the drivers scope and takes the rules of its family out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it. The rules of its family are taken out in the same call, each by the key it was recorded under, so the built-in patterns and a rule of the host for
	/// another family or pattern stay; the switches of the device type names stay. A host that does not hold the driver gets information and nothing changes. The normalizer of a container that was resolved before the call does not see the change.
	/// </remarks>
	public static IDriversBuilder RemoveCiscoAsaDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, CiscoAsaPlatform.Descriptor.Name);
		return TakeRulesOut(drivers, CiscoConfigData.AsaFamily);
	}

	/// <summary>Adds the four Cisco drivers to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>The same as <see cref="AddCiscoIosDriver"/>, <see cref="AddCiscoXrDriver"/>, <see cref="AddCiscoNxosDriver"/> and <see cref="AddCiscoAsaDriver"/>, in that order.</remarks>
	public static IDriversBuilder AddCiscoDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.AddCiscoIosDriver().AddCiscoXrDriver().AddCiscoNxosDriver().AddCiscoAsaDriver();
	}

	/// <summary>Removes the four Cisco drivers from the drivers scope and takes the rules of their families out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>The same as <see cref="RemoveCiscoIosDriver"/>, <see cref="RemoveCiscoXrDriver"/>, <see cref="RemoveCiscoNxosDriver"/> and <see cref="RemoveCiscoAsaDriver"/>, in that order. A host that does not hold a driver gets information for it and nothing changes.</remarks>
	public static IDriversBuilder RemoveCiscoDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.RemoveCiscoIosDriver().RemoveCiscoXrDriver().RemoveCiscoNxosDriver().RemoveCiscoAsaDriver();
	}

	/// <summary>Puts the configuration data of a family in force, on every call: after the removal of the driver this puts it back; while it is in force it changes nothing and writes nothing.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="family">The family of the driver.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	private static IDriversBuilder PutRulesInForce(IDriversBuilder drivers, ConfigFamilyId family)
	{
		_ = drivers.ConfigureConfigRules(rules => _ = CiscoConfigData.AddRules(rules, family));
		return drivers;
	}

	/// <summary>Takes the rules of a family out.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="family">The family of the driver.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	private static IDriversBuilder TakeRulesOut(IDriversBuilder drivers, ConfigFamilyId family)
	{
		_ = drivers.ConfigureConfigRules(rules => _ = CiscoConfigData.RemoveRules(rules, family));
		return drivers;
	}
}
