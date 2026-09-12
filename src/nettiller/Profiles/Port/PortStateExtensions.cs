// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// Reads the port-state profile of a device type from a <see cref="DeviceDriverRegistry"/>, and adds or replaces one on a platform while a package or a host configures NetTiller.
/// </summary>
/// <remarks>
/// <para>
/// <b>Where the answer comes from.</b> The reader asks the registry for the platform that the device type names (<see cref="DeviceDriverRegistry.TryGetPlatform"/>: the name, an alias or a key with a transport
/// suffix, the letter case and the white space around it do not matter; no driver is created for the call) and reads the entry of the platform under the key <see cref="PortStateProfile.KEY"/>, which is what the
/// descriptor of the driver holds, or what a package attached to the platform with <see cref="AddPortStateProfile"/> or <see cref="UpdatePortStateProfile"/> (an attachment beats the entry of the descriptor).
/// That entry is the only source: a platform with no entry has no profile (it fails closed), and an entry of another type under the key answers nothing, because it is not read as a profile.
/// </para>
/// <para>
/// The profile is then checked against the device type (<see cref="PortStateProfile.ExceptDeviceTypes"/>, without regard to case) and the answer is
/// built with the two flags derived from the descriptor of the platform (<see cref="ResolvedPortStateProfile"/>).
/// </para>
/// <para>
/// <b>Adding a profile.</b> <see cref="AddPortStateProfile"/> and <see cref="UpdatePortStateProfile"/> are one line over <see cref="DriversBuilderExtensions.AddPlatformExtension"/> and
/// <see cref="DriversBuilderExtensions.UpdatePlatformExtension"/>: the same eager checks, the same order and conflict rules, and the same behaviour for keyed credential domains, but the records they write carry the
/// owner of this package. They are verbs of the drivers scope, so they are called inside <c>ConfigureDrivers</c>. Two packages that add equal profiles (equal by content) are no conflict, and a profile goes when its
/// platform is removed.
/// </para>
/// </remarks>
public static class PortStateExtensions
{
	/// <summary>The owner of the records that the verbs of this package write: the full name of the assembly.</summary>
	private const string OWNER = "GoldBull.NetTiller.Profiles";

	/// <summary>Gets the port-state profile that applies to a device type.</summary>
	/// <param name="registry">The registry that describes the platforms.</param>
	/// <param name="deviceType">The device type, for example <c>cisco_ios</c> or <c>cisco_ioswlc</c>.</param>
	/// <returns>
	/// The profile with its derived flags, or <see langword="null"/> when <paramref name="deviceType"/> is <see langword="null"/>, blank or not registered, the platform has no profile, the entry under the key is
	/// of another type, or the profile does not apply to this device type (<see cref="PortStateProfile.ExceptDeviceTypes"/>).
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="registry"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A device type with no profile is one whose interfaces the port-down flow does not inspect: <c>generic</c>, the terminal servers, and <c>cisco_ioswlc</c>, which shares the descriptor of Cisco IOS. The method
	/// is named so that no instance member of <see cref="DeviceDriverRegistry"/> can ever shadow it. See <see cref="PortStateExtensions"/> for the sources of the answer.
	/// </remarks>
	public static ResolvedPortStateProfile? GetPortStateProfile(this DeviceDriverRegistry registry, string? deviceType)
	{
		ArgumentNullException.ThrowIfNull(registry);

		if (string.IsNullOrWhiteSpace(deviceType) || !registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform))
		{
			return null;
		}

		if (!platform.TryGetExtension(PortStateProfile.KEY, out PortStateProfile? profile) || !profile.AppliesTo(deviceType))
		{
			return null;
		}

		bool commitAfter = platform.Commit.Model == CommitModel.Candidate;
		return new ResolvedPortStateProfile(profile, commitAfter, SharedCandidate: commitAfter && platform.Commit.Lifetime == CandidateLifetime.Shared);
	}

	/// <summary>Adds a port-state profile to a platform.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="profile">The profile.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="profile"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="platform"/> is blank or not a platform name, or <paramref name="profile"/> does not validate (the message lists every path and quotes no value).</exception>
	/// <remarks>
	/// The rules are those of <see cref="DriversBuilderExtensions.AddPlatformExtension"/>: a profile that is equal by content to the one held is one, and a different profile for a platform whose descriptor holds a profile, or
	/// that holds another one, is a problem; <see cref="UpdatePortStateProfile"/> replaces the profile.
	/// </remarks>
	public static IDriversBuilder AddPortStateProfile(this IDriversBuilder drivers, string platform, PortStateProfile profile)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(profile);

		DriverOperations.AddExtension(drivers, OWNER, platform, profile);
		return drivers;
	}

	/// <summary>Replaces the port-state profile of a platform, whether the profile was added or the descriptor of the platform holds it.</summary>
	/// <param name="drivers">The drivers scope.</param>
	/// <param name="platform">The platform: its name or one of its aliases; the letter case and the white space around it do not matter.</param>
	/// <param name="profile">The profile that replaces the one held.</param>
	/// <returns>The same <paramref name="drivers"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="drivers"/>, <paramref name="platform"/> or <paramref name="profile"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The arguments are refused for the reasons given for <see cref="AddPortStateProfile"/>.</exception>
	/// <remarks>
	/// A platform that holds no profile, neither added nor in its descriptor, is a problem and nothing is attached. This is how a host applies a site policy to a platform it does not own: the profile wins over the one
	/// the descriptor holds.
	/// </remarks>
	public static IDriversBuilder UpdatePortStateProfile(this IDriversBuilder drivers, string platform, PortStateProfile profile)
	{
		ArgumentNullException.ThrowIfNull(drivers);
		ArgumentNullException.ThrowIfNull(profile);

		DriverOperations.UpdateExtension(drivers, OWNER, platform, profile);
		return drivers;
	}
}
