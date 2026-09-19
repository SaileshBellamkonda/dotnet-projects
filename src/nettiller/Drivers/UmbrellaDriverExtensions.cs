// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// The verbs of the umbrella package on the drivers scope of the NetTiller builder: the verbs that add and remove the default drivers and the verbs that add and remove the Linux drivers.
/// </summary>
/// <remarks>
/// <para>
/// A static class because its members are extension methods on <see cref="IDriversBuilder"/>. They are called inside the callback of <c>ConfigureDrivers</c>. The package holds the verbs only: the drivers are in the packages of the vendors, and
/// the verbs of this package call the verbs of those packages. <c>AddDefaultDrivers</c> adds the drivers of every vendor package that the umbrella references except the experimental one (Huawei), and <c>RemoveDefaultDrivers</c> removes them again. A host that wants the experimental drivers adds them with the verb of their package (<c>AddHuaweiDrivers</c>) and opts in to the diagnostic of that package; the generic driver, the one driver of
/// <c>NetTiller.Core</c> (it serves the terminal servers too), is there whether or not the verbs are called, and the verb that adds the Linux drivers adds the drivers of the Linux hosts and routers that run on Linux, one vendor package at a time. A host that needs one vendor only references that vendor package and calls its verb.
/// </para>
/// </remarks>
public static class UmbrellaDriverExtensions
{
	/// <summary>Adds the default drivers to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call adds the driver of every vendor package of the umbrella that is not experimental, which today are the MikroTik driver (<see cref="MikroTikDriverExtensions.AddMikroTikDriver"/>), the Nokia driver (<see cref="NokiaDriverExtensions.AddNokiaDriver"/>), the PaloAlto driver (<see cref="PaloAltoDriverExtensions.AddPaloAltoDriver"/>), the Juniper driver (<see cref="JuniperDriverExtensions.AddJuniperDriver"/>), the Fortinet driver (<see cref="FortinetDriverExtensions.AddFortinetDriver"/>), the Linux driver (<see cref="LinuxDriverExtensions.AddLinuxDriver"/>), the Frr driver (<see cref="FrrDriverExtensions.AddFrrDriver"/>), the Vyos driver (<see cref="VyosDriverExtensions.AddVyosDriver"/>), the Arista driver (<see cref="AristaDriverExtensions.AddAristaDriver"/>) and the four Cisco drivers (<see cref="CiscoDriverExtensions.AddCiscoDrivers"/>), in that order. Calling it again changes nothing. The generic driver, the one driver of
	/// <c>NetTiller.Core</c>, is in the container whether or not the call is made; the drivers of a vendor package are there only once a verb of that package, or this verb, was called.
	/// The experimental Huawei drivers are not among them: only the verbs of their own package add them.
	/// </remarks>
	public static IDriversBuilder AddDefaultDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.AddMikroTikDriver().AddNokiaDriver().AddPaloAltoDriver().AddJuniperDriver().AddFortinetDriver().AddLinuxDriver().AddFrrDriver().AddVyosDriver().AddAristaDriver().AddCiscoDrivers();
	}

	/// <summary>Removes the default drivers from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call removes the driver of every vendor package that <see cref="AddDefaultDrivers"/> adds, which today are the MikroTik driver (<see cref="MikroTikDriverExtensions.RemoveMikroTikDriver"/>), the Nokia driver (<see cref="NokiaDriverExtensions.RemoveNokiaDriver"/>), the PaloAlto driver (<see cref="PaloAltoDriverExtensions.RemovePaloAltoDriver"/>), the Juniper driver (<see cref="JuniperDriverExtensions.RemoveJuniperDriver"/>), the Fortinet driver (<see cref="FortinetDriverExtensions.RemoveFortinetDriver"/>), the Linux driver (<see cref="LinuxDriverExtensions.RemoveLinuxDriver"/>), the Frr driver (<see cref="FrrDriverExtensions.RemoveFrrDriver"/>), the Vyos driver (<see cref="VyosDriverExtensions.RemoveVyosDriver"/>), the Arista driver (<see cref="AristaDriverExtensions.RemoveAristaDriver"/>) and the four Cisco drivers (<see cref="CiscoDriverExtensions.RemoveCiscoDrivers"/>), in that order. A host that does not hold one gets information and nothing changes. An experimental driver that the host added stays. The
	/// generic driver, the one driver of <c>NetTiller.Core</c>, is not removed: it belongs to no vendor package, and it is protected from removal.
	/// </remarks>
	public static IDriversBuilder RemoveDefaultDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.RemoveMikroTikDriver().RemoveNokiaDriver().RemovePaloAltoDriver().RemoveJuniperDriver().RemoveFortinetDriver().RemoveLinuxDriver().RemoveFrrDriver().RemoveVyosDriver().RemoveAristaDriver().RemoveCiscoDrivers();
	}

	/// <summary>Adds the Linux drivers to the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>The call adds the drivers of the platforms that run on a Linux host, one package at a time: the Linux driver (<see cref="LinuxDriverExtensions.AddLinuxDriver"/>), the FRRouting driver (<see cref="FrrDriverExtensions.AddFrrDriver"/>) and the VyOS driver (<see cref="VyosDriverExtensions.AddVyosDriver"/>). Calling it again changes nothing.</remarks>
	public static IDriversBuilder AddLinuxDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.AddLinuxDriver().AddFrrDriver().AddVyosDriver();
	}

	/// <summary>Removes the Linux drivers from the drivers scope.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call removes the drivers that <see cref="AddLinuxDrivers"/> adds, one package at a time: the Linux driver (<see cref="LinuxDriverExtensions.RemoveLinuxDriver"/>), the FRRouting driver (<see cref="FrrDriverExtensions.RemoveFrrDriver"/>)
	/// and the VyOS driver (<see cref="VyosDriverExtensions.RemoveVyosDriver"/>), in that order. A host that does not hold one gets information and nothing changes.
	/// </remarks>
	public static IDriversBuilder RemoveLinuxDrivers(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		return drivers.RemoveLinuxDriver().RemoveFrrDriver().RemoveVyosDriver();
	}
}
