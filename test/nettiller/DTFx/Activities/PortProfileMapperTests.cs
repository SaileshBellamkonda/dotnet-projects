// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests for <see cref="PortProfileMapper"/>: the conversion of the port-state profile that the reader of the profiles project resolves for a platform into the plain data the port profile activity returns.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortProfileMapperTests
{
	/// <summary>Gets every device type of the default registry that has a port-state profile.</summary>
	/// <value>The device types, with their aliases.</value>
	public static TheoryData<string> DeviceTypesWithAProfile => [.. AllDrivers.Registry.DeviceTypes.Where(static deviceType => AllDrivers.Registry.GetPortStateProfile(deviceType) is not null)];

	/// <summary>
	/// Verifies that the vector of the next test is not vacuous: the default registry has profiles for the fourteen built-in platforms (thirteen different profiles: Huawei VRPv8 shares the profile of Huawei), and the
	/// mapper is tried on every key that carries one.
	/// </summary>
	[Fact]
	public void BuiltInPlatforms_HaveTheirProfiles()
	{
		// Act
		PortStateProfile[] profiles = [.. AllDrivers.Registry.DeviceTypes.Select(static deviceType => AllDrivers.Registry.GetPortStateProfile(deviceType)).OfType<ResolvedPortStateProfile>().Select(static state => state.Profile).Distinct(ReferenceEqualityComparer.Instance).Cast<PortStateProfile>()];

		// Assert
		Assert.True(profiles.Length >= 13, $"Only {profiles.Length} port-state profiles were found.");
		Assert.NotEmpty(DeviceTypesWithAProfile);
	}

	/// <summary>
	/// Verifies, for every device type with a profile, that the data carries each member of the resolved profile as it is: the templates and the pattern texts unchanged and in order, the name pattern, every flag
	/// (the two that the reader derives from the commit model of the platform included) and the device types that the profile excludes.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[MemberData(nameof(DeviceTypesWithAProfile))]
	public void ToDto_AProfileOfTheDefaultRegistry_CarriesEveryMember(string deviceType)
	{
		// Arrange
		ResolvedPortStateProfile state = AllDrivers.Registry.GetPortStateProfile(deviceType)!;
		PortStateProfile profile = state.Profile;

		// Act
		PortProfileV2 dto = PortProfileMapper.ToDto(state);

		// Assert
		Assert.Equal(profile.StatusCommand, dto.StatusCommand);
		Assert.Equal(profile.DiagnosticCommands, dto.DiagnosticCommands);
		Assert.Equal(profile.ShutdownCommands, dto.ShutdownCommands);
		Assert.Equal(profile.NoShutdownCommands, dto.NoShutdownCommands);
		Assert.Equal(profile.AdminDownPatterns, dto.AdminDownPatterns);
		Assert.Equal(profile.OperUpPatterns, dto.OperUpPatterns);
		Assert.Equal(profile.OperDownPatterns, dto.OperDownPatterns);
		Assert.Equal(profile.ErrDisabledPatterns, dto.ErrDisabledPatterns);
		Assert.Equal(profile.NotFoundPatterns, dto.NotFoundPatterns);
		Assert.Equal(profile.ManagementInterfacePatterns, dto.ManagementInterfacePatterns);
		Assert.Equal(profile.NamePattern, dto.NamePattern);
		Assert.Equal(state.CommitAfter, dto.CommitAfter);
		Assert.Equal(state.SharedCandidate, dto.SharedCandidate);
		Assert.Equal(profile.RequiresExplicitAllow, dto.RequiresExplicitAllow);
		Assert.Equal(profile.SupportsRemediation, dto.SupportsRemediation);
		Assert.Equal(profile.ExceptDeviceTypes, dto.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies that the two flags of the data are the ones the reader derives from the commit model of the platform: a shared candidate (Junos), a candidate of the session (IOS-XR) and a platform that commits at once
	/// (IOS), for the name and an alias.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="commitAfter">Whether a change needs a commit.</param>
	/// <param name="sharedCandidate">Whether the candidate is shared between sessions.</param>
	[Theory]
	[InlineData("juniper", true, true)]
	[InlineData("juniper_junos", true, true)]
	[InlineData("cisco_xr", true, false)]
	[InlineData("cisco_ios", false, false)]
	[InlineData("cisco_xe", false, false)]
	public void ToDto_TheDerivedFlags_FollowTheCommitModelOfThePlatform(string deviceType, bool commitAfter, bool sharedCandidate)
	{
		// Act
		PortProfileV2 dto = PortProfileMapper.ToDto(AllDrivers.Registry.GetPortStateProfile(deviceType)!);

		// Assert
		Assert.Equal(commitAfter, dto.CommitAfter);
		Assert.Equal(sharedCandidate, dto.SharedCandidate);
	}

	/// <summary>
	/// Verifies that the data mirrors the profile that the reader resolves member for member: every public member of <see cref="PortStateProfile"/> (but its key, which is the name of the extension and no part of the
	/// profile) and the two derived flags of <see cref="ResolvedPortStateProfile"/> have a member of the same name and type in <see cref="PortProfileV2"/> (and the other way round), so a member added to the one
	/// without the other fails here before a platform loses it on the way to the orchestration.
	/// </summary>
	[Fact]
	public void PortProfileV2_MirrorsTheMembersOfThePortStateProfileAndItsDerivedFlags()
	{
		// Arrange
		static IEnumerable<(string Name, Type Type)> Members(Type type)
			=> type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(static property => property.Name is not ("EqualityContract" or nameof(PortStateProfile.Key))).Select(static property => (property.Name, property.PropertyType));

		// Act
		(string Name, Type Type)[] profile =
		[
			.. Members(typeof(PortStateProfile)),
			(nameof(ResolvedPortStateProfile.CommitAfter), typeof(bool)),
			(nameof(ResolvedPortStateProfile.SharedCandidate), typeof(bool)),
		];
		(string Name, Type Type)[] dto = [.. Members(typeof(PortProfileV2))];

		// Assert
		Assert.Equal([.. profile.OrderBy(static member => member.Name, StringComparer.Ordinal)], [.. dto.OrderBy(static member => member.Name, StringComparer.Ordinal)]);
	}

	/// <summary>
	/// Verifies that the placeholder the orchestration renders its templates with is the one the profiles are written with.
	/// </summary>
	[Fact]
	public void ThePlaceholderOfTheData_IsThePlaceholderOfTheProfiles()
		=> Assert.Equal(PortStateProfile.INTERFACE_PLACEHOLDER, PortProfileV2.INTERFACE_PLACEHOLDER);

	/// <summary>
	/// Verifies that the lists of the data are copies: a list the caller of the mapper holds cannot be changed through the data, and the data cannot change the profile.
	/// </summary>
	[Fact]
	public void ToDto_Lists_AreCopiesOfTheProfilesLists()
	{
		// Arrange
		ResolvedPortStateProfile state = AllDrivers.Registry.GetPortStateProfile("cisco_ios")!;

		// Act
		PortProfileV2 dto = PortProfileMapper.ToDto(state);

		// Assert
		Assert.NotSame(state.Profile.DiagnosticCommands, dto.DiagnosticCommands);
		Assert.NotSame(state.Profile.AdminDownPatterns, dto.AdminDownPatterns);
		Assert.NotSame(state.Profile.ExceptDeviceTypes, dto.ExceptDeviceTypes);
	}

	/// <summary>
	/// Verifies that a missing profile is refused with an argument exception.
	/// </summary>
	[Fact]
	public void ToDto_WithoutAProfile_Throws()
		=> Assert.Throws<ArgumentNullException>(static () => PortProfileMapper.ToDto(null!));
}
