// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Nokia;

/// <summary>
/// The verbs of the Nokia package on the drivers scope of the NetTiller builder: the verb that adds the driver of Nokia SR Linux and the verb that removes it.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver serves the platform <c>nokia_srl</c> and no alias; it is not part of
/// <c>AddNetTiller()</c>, so a host that talks to an SR Linux router adds it here or through the umbrella package (<c>AddDefaultDrivers</c>). The driver carries what belongs to its platform: the detection fingerprints and the port-state profile are part of its
/// description, so the verb that adds it puts them in force and the verb that removes it takes them out again. The platform applies every configuration family and so brings no configuration rule, and the driver has no setting a host could change, so the package
/// has no update verb.
/// </para>
/// </remarks>
public static class NokiaDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.Nokia";

	/// <summary>The group of the driver, which the group verb of the drivers scope removes it by.</summary>
	internal const string GROUP = "Nokia";

	// One object for every call: adding the driver again is recognized as the same item and changes nothing.
	private static readonly DriverDefinition _definition = new(GROUP, NokiaSrlPlatform.Descriptor, static _ => new NokiaSrlDriver());

	/// <summary>Adds the Nokia SR Linux driver to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver is added under the key <c>nokia_srl</c> and the owner of this package, in the group <c>Nokia</c>. Adding it again changes nothing. A driver of another owner under the same key is a problem and nothing is added.
	/// </remarks>
	public static IDriversBuilder AddNokiaDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _definition);
		return drivers;
	}

	/// <summary>Removes the Nokia SR Linux driver from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it: its detection fingerprints and its port-state profile are part of its description. A host that does not hold the driver gets information and nothing changes. The verbs of the drivers
	/// scope that remove a driver by key or by group take out the same things, because the platform has no configuration rule that stays behind.
	/// </remarks>
	public static IDriversBuilder RemoveNokiaDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, NokiaSrlPlatform.Descriptor.Name);
		return drivers;
	}
}
