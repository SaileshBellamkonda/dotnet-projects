// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.NetTiller.Profiles.Port.PortProfileSamples;

namespace GoldBull.NetTiller.Profiles.Port;

/// <summary>
/// Tests of <see cref="PortStateExtensions.AddPortStateProfile"/> and <see cref="PortStateExtensions.UpdatePortStateProfile"/>: the eager checks, the profile in the registry of the container, the keyed credential
/// domains, and the conflicts that the validation of the options reports.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortStateDependencyInjectionTests
{
	private const string OWNER = "GoldBull.NetTiller.Profiles";

	private const string OTHER_VALUE = "The item is there with another value, so this call changed nothing. Update it to change it.";

	private const string CONFLICT_MESSAGE = "NetTiller feature problem on the seam 'platform-data' (key 'extension.generic.port-state'): " + OTHER_VALUE;

	private static NetTillerOptions OptionsOf(ServiceProvider provider) => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

	/// <summary>
	/// Verifies that a profile added to a built-in platform is read by the reader on the registry of the container, for the keys of the platform, that the built-in registry is not touched, and that the add is
	/// recorded with the owner of this package.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ToABuiltInPlatform_IsReadOnTheRegistryOfTheContainerOnly()
	{
		// Arrange
		ServiceCollection services = new();
		PortStateProfile profile = Valid();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		INetTillerBuilder returned = builder.ConfigureDrivers(drivers => Assert.Same(drivers, drivers.AddPortStateProfile("generic", profile)));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Same(builder, returned);
		Assert.Same(profile, registry.GetPortStateProfile("generic")!.Profile);
		Assert.Null(AllDrivers.Registry.GetPortStateProfile("generic"));
		Assert.Empty(registry.VerifyExtensions());
		Assert.NotNull(OptionsOf(provider));
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.generic.port-state", FeatureAction.Added, FeatureScope.Container, null, OWNER), provider.GetRequiredService<FeatureCatalog>().History);
	}

	/// <summary>
	/// Verifies that a profile added for a platform that a plugin registers in the same callback chain is read for it, whichever call comes first.
	/// </summary>
	/// <param name="profileFirst"><see langword="true"/> when the profile is added before the driver.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddPortStateProfile_ForANewPlatform_IsReadWhicheverIsAddedFirst(bool profileFirst)
	{
		// Arrange
		ServiceCollection services = new();
		PortStateProfile profile = Valid();
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();
		static void AddDriver(INetTillerBuilder target) => _ = target.ConfigureDrivers(static drivers => AddPlatforms(drivers, Platform("acme_os")));
		void AddProfile(INetTillerBuilder target) => _ = target.ConfigureDrivers(drivers => drivers.AddPortStateProfile("acme_os", profile));

		// Act
		if (profileFirst)
		{
			AddProfile(builder);
			AddDriver(builder);
		}
		else
		{
			AddDriver(builder);
			AddProfile(builder);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.Same(profile, registry.GetPortStateProfile("acme_os")!.Profile);
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an update overrules what was added, that the update is recorded as one, and that the options are valid.
	/// </summary>
	[Fact]
	public void UpdatePortStateProfile_AfterAnAddition_OverrulesIt()
	{
		// Arrange
		ServiceCollection services = new();
		PortStateProfile replacement = Valid() with { RequiresExplicitAllow = true };
		INetTillerBuilder builder = services.AddNetTillerWithDefaultDrivers();

		// Act
		INetTillerBuilder returned = builder.ConfigureDrivers(drivers => Assert.Same(drivers, drivers.AddPortStateProfile("generic", Valid()).UpdatePortStateProfile("generic", replacement)));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Assert
		Assert.Same(builder, returned);
		Assert.Same(replacement, provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile("generic")!.Profile);
		Assert.NotNull(OptionsOf(provider));
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.generic.port-state", FeatureAction.Updated, FeatureScope.Container, null, OWNER), provider.GetRequiredService<FeatureCatalog>().History);
	}

	/// <summary>
	/// Verifies that equal profiles added from the default domain and from keyed domains are no conflict, though the registry is one for all of them, because the lists are compared by content.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_EqualProfilesFromTwoDomains_AreNoConflict()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => drivers.AddPortStateProfile("generic", Valid()));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureDrivers(static drivers => drivers.AddPortStateProfile("generic", Valid()));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions unnamed = OptionsOf(provider);
		NetTillerOptions lab = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");

		// Assert
		Assert.NotNull(unnamed);
		Assert.NotNull(lab);
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		Assert.Empty(registry.VerifyExtensions());
		Assert.Empty(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(Valid(), registry.GetPortStateProfile("generic")!.Profile);
	}

	/// <summary>
	/// Verifies that different profiles added to one platform from two domains fail the validation of the options, of the default domain and of the keyed one, with the fixed text of the problem, that the text quotes
	/// no value of either profile, and that the first profile is the one in force.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_DifferentProfilesFromTwoDomains_FailTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => drivers.AddPortStateProfile("generic", Valid()));
		_ = services.AddNetTiller(serviceKey: "lab").ConfigureDrivers(static drivers => drivers.AddPortStateProfile("generic", Valid() with { RequiresExplicitAllow = true }));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException unnamed = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider));
		OptionsValidationException named = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab"));

		// Assert
		Assert.Equal(CONFLICT_MESSAGE, Assert.Single(unnamed.Failures));
		Assert.Equal(CONFLICT_MESSAGE, Assert.Single(named.Failures));
		Assert.Equal(Valid(), provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile("generic")!.Profile);
	}

	/// <summary>
	/// Verifies that a profile added to a platform that no driver is registered under fails the validation of the options, with the fixed text of the registry.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_ToAPlatformWithoutADriver_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => drivers.AddPortStateProfile("acme_os", Valid()));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider));

		// Assert
		Assert.Equal("The extension 'port-state' is attached to the platform 'acme_os', which no driver of the registry is registered under.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that the platform of a profile goes with it: removing the driver removes the profile that was added to it, so the platform is gone and nothing is left to fail the validation of the options.
	/// </summary>
	[Fact]
	public void RemoveDriver_OfAPlatformWithAnAddedProfile_RemovesTheProfileToo()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => AddPlatforms(drivers, Platform("acme_os")).AddPortStateProfile("acme_os", Valid()).RemoveDriver("acme_os"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotNull(OptionsOf(provider));
		Assert.Null(registry.GetPortStateProfile("acme_os"));
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that updating a platform that holds no profile is a problem with the owner of this package that fails the validation of the options, and attaches nothing.
	/// </summary>
	[Fact]
	public void UpdatePortStateProfile_OfAPlatformThatHoldsNone_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithDefaultDrivers().ConfigureDrivers(static drivers => drivers.UpdatePortStateProfile("generic", Valid()));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider));

		// Assert
		FeatureFinding finding = Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.generic.port-state", null, FeatureSeverity.Problem, finding.Text, OWNER), finding);
		Assert.Contains("extension.generic.port-state", Assert.Single(failure.Failures), StringComparison.Ordinal);
		Assert.Null(provider.GetRequiredService<DeviceDriverRegistry>().GetPortStateProfile("generic"));
	}

	/// <summary>
	/// Verifies that the arguments are checked at the call, with the parameter names of this method, and that a refused call records nothing.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_WithArgumentsThatAreNotValid_ThrowsAtTheCallAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		int registered = services.Count;
		PortStateProfile profile = Valid();

		// Act & Assert
		builder.ConfigureDrivers(drivers =>
		{
			Assert.Equal("drivers", Assert.Throws<ArgumentNullException>(() => PortStateExtensions.AddPortStateProfile(null!, "generic", profile)).ParamName);
			Assert.Equal("drivers", Assert.Throws<ArgumentNullException>(() => PortStateExtensions.UpdatePortStateProfile(null!, "generic", profile)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentNullException>(() => drivers.AddPortStateProfile(null!, profile)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentException>(() => drivers.UpdatePortStateProfile("Not A Platform", profile)).ParamName);
			Assert.Equal("profile", Assert.Throws<ArgumentNullException>(() => drivers.AddPortStateProfile("generic", null!)).ParamName);
			Assert.Equal("profile", Assert.Throws<ArgumentNullException>(() => drivers.UpdatePortStateProfile("generic", null!)).ParamName);
		});
		Assert.Equal(registered, services.Count);
		Assert.Empty(DriverHistory(services));
	}

	/// <summary>
	/// Verifies that a profile that does not validate is refused at the call, with the paths of the problems in the message and no value in it.
	/// </summary>
	[Fact]
	public void AddPortStateProfile_WithAProfileThatIsNotValid_ThrowsAtTheCallWithThePathsOfTheProblems()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller();
		int registered = services.Count;
		ArgumentException? failure = null;

		// Act
		builder.ConfigureDrivers(drivers => failure = Assert.Throws<ArgumentException>(() => drivers.AddPortStateProfile("generic", Valid() with { StatusCommand = "port-state-marker-4c1e", AdminDownPatterns = ["("] })));

		// Assert
		Assert.NotNull(failure);
		Assert.Contains("Extensions[port-state].StatusCommand", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Extensions[port-state].AdminDownPatterns[0]", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("port-state-marker-4c1e", failure.Message, StringComparison.Ordinal);
		Assert.Equal(registered, services.Count);
		Assert.Empty(DriverHistory(services));
	}

	private static IReadOnlyList<FeatureRecord> DriverHistory(IServiceCollection services)
	{
		using ServiceProvider provider = services.BuildServiceProvider();
		return [.. provider.GetRequiredService<FeatureCatalog>().History.Where(static record => record.Seam is FeatureSeams.DRIVER or FeatureSeams.PLATFORM_DATA)];
	}
}
