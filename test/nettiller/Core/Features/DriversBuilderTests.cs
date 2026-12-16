// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the four primitives of the drivers scope (add, remove, remove a group, update) and of the opener that runs the callback: what they do to the registry the container builds, what they record, and the findings
/// they write.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class DriversBuilderTests
{
	private const string OWNER = DriverScopes.OWNER;

	private const string OTHER = DriverScopes.OTHER_OWNER;

	// The fixed texts, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_BY_ANOTHER = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	private const string OTHER_DEFINITION = "The driver was added before by the same package, so this call changed nothing. Update it to change it.";

	private const string NAME_TAKEN = "A name of the driver is taken by another driver or by an alias, so the driver was not added.";

	private const string NOTHING_TO_REMOVE = "There was nothing to remove.";

	private const string NOTHING_TO_UPDATE = "There was nothing to update, so this call changed nothing.";

	private const string PROTECTED = "The generic driver serves the terminal servers and is protected, so it was not removed.";

	private const string RENAMES = "The change gave the driver another name, which is its key, so the driver was left as it was.";

	private const string TAKES_NAME = "The change gave the driver a name or an alias that another driver or an alias holds, so the driver was left as it was.";

	private const string EVERY_DOMAIN = "The call belongs to the whole container, so it applies to every credential domain, not only to the one of this builder.";

	#region Add

	/// <summary>
	/// Verifies that a driver that is added is registered under its key and under no variant of a transport, that the built-in drivers stay, that the registry is not the shared default, and that the add is recorded.
	/// </summary>
	[Fact]
	public void Add_ANewDriver_IsRegisteredUnderItsKeysAndRecorded()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.IsType<DescriptorDriver>(registry.Resolve("acme_os"));
		Assert.False(registry.IsSupported("acme_os_ssh"));
		Assert.False(registry.IsSupported("acme_os_telnet"));
		Assert.True(registry.IsSupported("generic"));
		Assert.False(DeviceDriverRegistry.Default.IsSupported("acme_os"));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, "acme_os", FeatureAction.Added, FeatureScope.Container, null, OWNER), Assert.Single(catalog.Effective));
	}

	/// <summary>
	/// Verifies that a driver whose description accepts a login dialog is registered under its one key, and that the login styles it accepts follow the description and not a separate registration call.
	/// </summary>
	[Fact]
	public void Add_ADriverThatAcceptsADialogLogin_IsRegisteredUnderItsOneKeyAndAcceptsTheStyle()
	{
		// Arrange
		DriverDefinition both = new("Acme", new PlatformDescriptor { Name = "acme_os", AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog] }, static platform => new DescriptorDriver(platform));
		DriverDefinition telnetOnly = new("Acme", new PlatformDescriptor { Name = "lab_os", AcceptedLogins = [TransportLoginStyle.InBandDialog] }, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.Add(OWNER, both).Add(OWNER, telnetOnly));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal([TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog], registry.Resolve("acme_os").Platform.AcceptedLogins);
		Assert.Equal([TransportLoginStyle.InBandDialog], registry.Resolve("lab_os").Platform.AcceptedLogins);
		Assert.False(registry.IsSupported("acme_os_telnet"));
		Assert.False(registry.IsSupported("lab_os_telnet"));
	}

	/// <summary>
	/// Verifies that adding the same definition again from the same owner changes nothing: no second record, no finding and no new registration in the service collection.
	/// </summary>
	[Fact]
	public void Add_TheSameDefinitionAgain_ChangesNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")));
		int registrations = services.Count;
		int records = DriverScopes.CatalogOf(services).History.Count;

		// Act
		_ = builder.ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")));

		// Assert
		Assert.Equal(registrations, services.Count);
		Assert.Equal(records, DriverScopes.CatalogOf(services).History.Count);
		Assert.Empty(DriverScopes.Findings(services, FeatureSeams.DRIVER));
	}

	/// <summary>
	/// Verifies that a key that another owner holds is a problem with fixed text, that the first owner's driver stays, and that the options of NetTiller fail with it, so two owners on one key stop the host.
	/// </summary>
	[Fact]
	public void Add_ByASecondOwnerOnOneKey_IsAProblemAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os", "First")));
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => drivers.Add(OTHER, DriverScopes.Definition("acme_os", "Second")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_os", null, FeatureSeverity.Problem, ADDED_BY_ANOTHER, OTHER), Assert.Single(catalog.Findings));
		Assert.Equal(OWNER, Assert.Single(catalog.Effective).Owner);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key 'acme_os'): {ADDED_BY_ANOTHER}"], failure.Failures);
		Assert.IsType<DescriptorDriver>(provider.GetRequiredService<DeviceDriverRegistry>().Resolve("acme_os"));
	}

	/// <summary>
	/// Verifies that a key of a built-in driver is held by the library, so adding it is the same problem, and the built-in driver stays.
	/// </summary>
	[Fact]
	public void Add_AKeyOfABuiltInDriver_IsAProblemAndTheBuiltInDriverStays()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("generic")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "generic", null, FeatureSeverity.Problem, ADDED_BY_ANOTHER, OWNER), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.IsType<TerminalServerDriver>(registry.Resolve("generic"));
	}

	/// <summary>
	/// Verifies that the same owner adding a key with another definition is information that says to update and not a problem, because only another owner on a key is a conflict, and that the first definition stays.
	/// </summary>
	[Fact]
	public void Add_ByTheSameOwnerWithAnotherDefinition_IsInformationThatSaysToUpdate()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os", "First")).Add(OWNER, DriverScopes.Definition("acme_os", "Second")));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_os", null, FeatureSeverity.Information, OTHER_DEFINITION, OWNER), Assert.Single(catalog.Findings));
		Assert.Single(catalog.History);
	}

	/// <summary>
	/// Verifies that a verb of a package that is called once for each credential domain, and builds its definition anew in the verb, adds the driver once and does not fail the options: an equal definition that is
	/// not the same object is no conflict.
	/// </summary>
	[Fact]
	public void Add_ByTheSameOwnerWithAFreshButEqualDefinition_ChangesNothingAndIsNoProblem()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder lab = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		INetTillerBuilder shared = services.AddNetTillerWithoutDefaultRecords();

		// Act
		_ = shared.ConfigureDrivers(static drivers => drivers.Add(OWNER, FreshDefinition()));
		_ = lab.ConfigureDrivers(static drivers => drivers.Add(OWNER, FreshDefinition()));
		using ServiceProvider provider = services.BuildServiceProvider();
		NetTillerOptions options = provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

		// Assert
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		Assert.NotNull(options);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.Single(catalog.History, static record => record.Action == FeatureAction.Added);
		Assert.IsType<DescriptorDriver>(provider.GetRequiredService<DeviceDriverRegistry>().Resolve("fresh_os"));
	}

	private static DriverDefinition FreshDefinition() => new("Acme", new PlatformDescriptor { Name = "fresh_os" }, CreateDriver);

	private static DescriptorDriver CreateDriver(PlatformDescriptor platform) => new(platform);

	/// <summary>
	/// Verifies that a driver whose alias is the name of another driver is a problem and is not added, so a name never answers two drivers.
	/// </summary>
	[Fact]
	public void Add_ADriverWhoseAliasIsTaken_IsAProblemAndIsNotAdded()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "terminal_server")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_os", null, FeatureSeverity.Problem, NAME_TAKEN, OWNER), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.False(registry.IsSupported("acme_os"));
		Assert.IsType<TerminalServerDriver>(registry.Resolve("terminal_server"));
	}

	/// <summary>
	/// Verifies that the arguments are checked at the call, with exceptions that do not quote the value, and that a refused call records nothing.
	/// </summary>
	[Fact]
	public void Add_WithArgumentsThatAreNotValid_ThrowsAtTheCallAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		int registrations = services.Count;
		DriverDefinition valid = DriverScopes.Definition("acme_os");

		// Act and Assert
		builder.ConfigureDrivers(drivers =>
		{
			Assert.Equal("owner", Assert.Throws<ArgumentNullException>(() => drivers.Add(null!, valid)).ParamName);
			Assert.Equal("owner", Assert.Throws<ArgumentException>(() => drivers.Add("not a name", valid)).ParamName);
			Assert.Equal("driver", Assert.Throws<ArgumentNullException>(() => drivers.Add(OWNER, null!)).ParamName);
			Assert.Equal("driver", Assert.Throws<ArgumentNullException>(() => drivers.Add(OWNER, valid with { Factory = null! })).ParamName);
			Assert.Equal("driver", Assert.Throws<ArgumentException>(() => drivers.Add(OWNER, valid with { Group = "not a group" })).ParamName);
			ArgumentException invalid = Assert.Throws<ArgumentException>(() => drivers.Add(OWNER, valid with { Platform = new PlatformDescriptor { Name = "Quoted Marker 3f9a" } }));
			Assert.Equal("driver", invalid.ParamName);
			Assert.DoesNotContain("Marker", invalid.Message, StringComparison.Ordinal);
		});
		Assert.Equal(registrations, services.Count);
		Assert.Empty(DriverScopes.CatalogOf(services).History);
	}

	#endregion

	#region Update

	/// <summary>
	/// Verifies that updating a built-in driver replaces its factory in place, so the registry creates the changed driver for the key and for the aliases of its platform, and records an update; the aliases stay,
	/// because the driver is not removed.
	/// </summary>
	[Fact]
	public void Update_TheFactoryOfABuiltInDriver_ChangesTheDriverAndKeepsWhatHangsOnIt()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Update(OWNER, "generic", static definition => definition with { Factory = static platform => new DescriptorDriver(platform) }));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.IsType<DescriptorDriver>(registry.Resolve("generic"));
		Assert.IsType<DescriptorDriver>(registry.Resolve("terminal_server"));
		Assert.True(registry.IsSupported("generic_termserver"));
		Assert.Equal(new FeatureRecord(FeatureSeams.DRIVER, "generic", FeatureAction.Updated, FeatureScope.Container, null, OWNER), Assert.Single(catalog.History));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that updating a driver that is not there is a problem and registers nothing.
	/// </summary>
	[Fact]
	public void Update_OfAnAbsentDriver_IsAProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Update(OWNER, "nowhere_os", static definition => definition));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "nowhere_os", null, FeatureSeverity.Problem, NOTHING_TO_UPDATE, OWNER), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.False(registry.IsSupported("nowhere_os"));
	}

	/// <summary>
	/// Verifies that a change that gives the platform another name is a problem, because the name is the key, and that the driver stays as it was.
	/// </summary>
	[Fact]
	public void Update_ThatRenamesThePlatform_IsAProblemAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Update(OWNER, "generic", static definition => definition with { Platform = definition.Platform with { Name = "other_generic" } }));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "generic", null, FeatureSeverity.Problem, RENAMES, OWNER), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.True(registry.IsSupported("generic"));
		Assert.False(registry.IsSupported("other_generic"));
	}

	/// <summary>
	/// Verifies that a change that takes the alias of another driver is a problem and the driver stays as it was.
	/// </summary>
	[Fact]
	public void Update_ThatTakesTheAliasOfAnotherDriver_IsAProblemAndChangesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os"))
			.Update(OWNER, "acme_os", static definition => definition with { Platform = definition.Platform with { Aliases = ["terminal_server"] } }));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_os", null, FeatureSeverity.Problem, TAKES_NAME, OWNER), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.IsType<TerminalServerDriver>(registry.Resolve("terminal_server"));
	}

	/// <summary>
	/// Verifies that a change that returns nothing, or a definition that is not valid, is refused at the call.
	/// </summary>
	[Fact]
	public void Update_WithAChangeThatReturnsNothingOrAnInvalidDefinition_Throws()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		builder.ConfigureDrivers(static drivers =>
		{
			Assert.Equal("change", Assert.Throws<ArgumentNullException>(() => drivers.Update(OWNER, "generic", null!)).ParamName);
			Assert.Equal("deviceType", Assert.Throws<ArgumentException>(() => drivers.Update(OWNER, " ", static definition => definition)).ParamName);
			_ = Assert.Throws<InvalidOperationException>(() => drivers.Update(OWNER, "generic", static _ => null!));
			Assert.Equal("change", Assert.Throws<ArgumentException>(() => drivers.Update(OWNER, "generic", static definition => definition with { Group = "not a group" })).ParamName);
		});
	}

	#endregion
}
