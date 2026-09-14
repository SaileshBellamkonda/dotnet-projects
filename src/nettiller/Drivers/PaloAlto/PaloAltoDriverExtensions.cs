// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// The verbs of the PaloAlto package on the drivers scope of the NetTiller builder: the verbs that add and remove the driver of Palo Alto Networks PAN-OS, and the verb that changes its settings.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The driver serves the platform <c>paloalto_panos</c> and no alias; it is not part of
/// <c>AddNetTiller()</c>, so a host that talks to a PAN-OS firewall adds it here or through the umbrella package (<c>AddDefaultDrivers</c>). The driver carries what belongs to its platform: the detection fingerprint, the port-state profile and the config family
/// are part of its description, so the verb that adds it puts them in force and the verb that removes it takes them out again. The driver has one setting a host can change, whether a failed send is rolled back by itself, which <see cref="UpdatePaloAltoDriver"/> names. The platform names its own config family, which holds no pattern of its own. The rows that mask the secrets of a PAN-OS configuration (the XML elements and the IKE pre-shared key) are built into NetTiller.Core: they are in force whether or not the driver is registered, and they belong to the package of neither verb.
/// </para>
/// </remarks>
public static class PaloAltoDriverExtensions
{
	/// <summary>The owner the verbs of this package record in the feature log: the full name of the assembly that defines them.</summary>
	internal const string OWNER = "GoldBull.NetTiller.Drivers.PaloAlto";

	/// <summary>The group of the driver, which the group verb of the drivers scope removes it by.</summary>
	internal const string GROUP = "PaloAlto";

	// One object for every call: adding the driver again is recognized as the same item and changes nothing.
	private static readonly DriverDefinition _definition = new(GROUP, PanOsPlatform.Descriptor, static _ => new PaloAltoPanosDriver());

	/// <summary>Adds the PAN-OS driver to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The driver is added under the key <c>paloalto_panos</c> and the owner of this package, in the group <c>PaloAlto</c>. Adding it again changes nothing. A driver of another owner under the same key is a problem and nothing is added.
	/// </para>
	/// </remarks>
	public static IDriversBuilder AddPaloAltoDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Add(OWNER, _definition);
		return drivers;
	}

	/// <summary>Removes the PAN-OS driver from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The driver goes with everything that hangs on it, whoever attached it: its detection fingerprint, its port-state profile and its config family are part of its description. A host that does not hold the driver gets information and nothing changes.
	/// The verbs of the drivers scope that remove a driver by key or by group take out the same things. What stays behind is not part of the description: the redaction rows for the XML elements and the IKE pre-shared key of PAN-OS are built into NetTiller.Core and stay in force whether or not the driver is registered, so this verb does not withdraw them.
	/// </remarks>
	public static IDriversBuilder RemovePaloAltoDriver(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		_ = drivers.Remove(OWNER, PanOsPlatform.Descriptor.Name);
		return drivers;
	}

	/// <summary>Changes the settings of the PAN-OS driver, for example whether a failed send is rolled back by itself.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="configure">Receives the options, which start from their defaults, and sets them.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// <para>
	/// The callback runs at once, and the driver is changed in place: everything that hangs on the driver stays, and the driver that the registry creates for each session carries the options. A call replaces what an earlier call set, because the
	/// options start from their defaults each time. A driver that is not in the drivers scope when the verb is called is a start-up problem: add the driver first, with <see cref="AddPaloAltoDriver"/> or the umbrella package.
	/// </para>
	/// <code>
	/// services.AddNetTiller("NetTiller")
	///     .ConfigureDrivers(static drivers => drivers
	///         .AddPaloAltoDriver()
	///         .UpdatePaloAltoDriver(static options => options.AutomaticRollback = false));
	/// </code>
	/// </remarks>
	public static IDriversBuilder UpdatePaloAltoDriver(this IDriversBuilder drivers, Action<PaloAltoDriverOptions> configure)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(configure);

		PaloAltoDriverOptions options = new();
		configure(options);
		bool automaticRollback = options.AutomaticRollback;

		IDriversBuilder updated = drivers.Update(OWNER, PanOsPlatform.Descriptor.Name, definition => definition with { Factory = _ => new PaloAltoPanosDriver { AutomaticRollback = automaticRollback } });
		return options.EnterSequence is { } enterSequence ? updated.UpdateEnterSequence(PanOsPlatform.Descriptor.Name, enterSequence) : updated;
	}
}
