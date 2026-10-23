// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Drivers;

/// <summary>
/// The device types of two platforms that belong to no vendor, for a test that needs a device of another family than the one under test.
/// </summary>
/// <remarks>
/// <para>
/// A test of a vendor package must not name the device type of another vendor (<c>cisco_ios</c>, <c>linux</c>, and so on) to stand for "a device of another family": the driver of that vendor leaves the core
/// or is not part of the container of the test, and the name then resolves to every family, which applies the rules of the package under test to it. The probe types do not depend on any vendor.
/// </para>
/// <para>
/// <see cref="OTHER_FAMILY"/> is a platform whose configuration family is a family of its own that no rule names, and <see cref="NO_FAMILY"/> is a platform with no configuration family. Both apply only the patterns that every
/// platform shares, so a line that a family-scoped rule of a package drops is kept for them. <see cref="AddProbeDevices"/> adds both to the drivers scope of a test host, next to the driver under test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants are named in upper case with underscores, as everywhere in this repository.")]
public static class ProbeDevices
{
	/// <summary>The device type of the platform whose configuration family is a family of its own.</summary>
	public const string OTHER_FAMILY = "probe_other_family";

	/// <summary>The device type of the platform that has no configuration family.</summary>
	public const string NO_FAMILY = "probe_no_family";

	private const string OTHER_FAMILY_NAME = "probe_family";

	/// <summary>Adds the two probe platforms, each served by a driver that is nothing but its description.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <returns>The same scope, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The registry of the test kit holds no generic platform to take the description from.</exception>
	/// <remarks>The description of each probe is the one of the generic platform with its own name, no alias and its configuration family. The scope takes the two probes under the owner of the test kit, so a host adds them once.</remarks>
	public static IDriversBuilder AddProbeDevices(this IDriversBuilder drivers)
	{
		ArgumentNullException.ThrowIfNull(drivers);

		if (!AllDrivers.Registry.TryGetPlatform("generic", out PlatformDescriptor? generic))
		{
			throw new InvalidOperationException("The registry of the test kit holds no generic platform.");
		}

		PlatformDescriptor otherFamily = generic with { Name = OTHER_FAMILY, Aliases = [], ConfigFamily = ConfigFamilyId.FromName(OTHER_FAMILY_NAME) };
		PlatformDescriptor noFamily = generic with { Name = NO_FAMILY, Aliases = [], ConfigFamily = ConfigFamilyId.None };
		return drivers
			.AddDriver(otherFamily, () => new DescriptorDriver(otherFamily))
			.AddDriver(noFamily, () => new DescriptorDriver(noFamily));
	}
}
