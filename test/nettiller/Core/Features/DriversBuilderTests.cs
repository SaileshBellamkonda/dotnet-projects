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
public sealed class DriversBuilderTests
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

	#region Remove

	/// <summary>
	/// Verifies that removing a driver removes every key of its platform, its aliases included, and leaves the other drivers, and that it records the removal with the actor as the owner.
	/// </summary>
	[Fact]
	public void Remove_ADriver_RemovesEveryKeyOfItsPlatform()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old", "acme_older"))
			.Add(OWNER, DriverScopes.Definition("beta_os"))
			.Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		foreach (string key in (string[])["acme_os", "acme_old", "acme_older"])
		{
			Assert.False(registry.IsSupported(key), key);
		}

		Assert.DoesNotContain(registry.DeviceTypes, key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && platform.Name == "acme_os");
		Assert.True(registry.IsSupported("beta_os"));
		Assert.True(registry.IsSupported("generic"));
		Assert.Contains(new FeatureRecord(FeatureSeams.DRIVER, "acme_os", FeatureAction.Removed, FeatureScope.Container, null, OWNER), catalog.History);
		Assert.DoesNotContain(catalog.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that removing a key that is not the key of a driver removes nothing and is information, and that an alias of a driver is not its key.
	/// </summary>
	[Fact]
	public void Remove_AKeyThatIsNotADriver_IsInformationAndRemovesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old")).Remove(OWNER, "nowhere_os").Remove(OWNER, "acme_old"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.DRIVER, "nowhere_os", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, OWNER),
				new FeatureFinding(FeatureSeams.DRIVER, "acme_old", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, OWNER),
			],
			DriverScopes.Findings(services, FeatureSeams.DRIVER));
		Assert.True(registry.IsSupported("acme_old"));
		Assert.True(registry.IsSupported("acme_os"));
	}

	/// <summary>
	/// Verifies that the generic driver, which serves the terminal servers too, is protected: removing it by its key or by the name of the terminal server is a problem and changes nothing.
	/// </summary>
	/// <param name="deviceType">The name the removal is asked for.</param>
	[Theory]
	[InlineData("generic")]
	[InlineData("terminal_server")]
	[InlineData("generic_termserver")]
	public void Remove_TheGenericDriver_IsAProblemAndChangesNothing(string deviceType)
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.RemoveDriver(deviceType));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, deviceType, null, FeatureSeverity.Problem, PROTECTED, "GoldBull.NetTiller.Core"), Assert.Single(DriverScopes.Findings(services, FeatureSeams.DRIVER)));
		Assert.True(registry.IsSupported("generic"));
		Assert.True(registry.IsSupported("terminal_server"));
		Assert.True(registry.IsSupported("generic_termserver"));
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor that is recorded and never a filter: a package removes the driver another package added.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwnerThanTheOneThatAdded_RemovesTheDriverAndRecordsTheActor()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")).Remove(OTHER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Empty(catalog.Effective);
		Assert.Equal(
			[FeatureAction.Added, FeatureAction.Removed],
			catalog.History.Select(static record => record.Action));
		Assert.Equal(OTHER, catalog.History[1].Owner);
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a key that has been removed can be added again, as a new driver, by the same owner or by another.
	/// </summary>
	[Fact]
	public void Remove_ThenAddTheKeyAgain_RegistersTheNewDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "First"))
			.Remove(OWNER, "acme_os")
			.Add(OTHER, DriverScopes.Definition("acme_os", "Second")));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal(OTHER, Assert.Single(catalog.Effective).Owner);
		Assert.Empty(catalog.Findings);
		Assert.True(DriverScopes.RegistryOf(services).IsSupported("acme_os"));
	}

	#endregion

	#region Remove a group

	/// <summary>
	/// Verifies that removing a group removes every driver of the group, whatever the case of the name, and nothing else.
	/// </summary>
	[Fact]
	public void RemoveGroup_OfAGroupOfDrivers_RemovesEveryDriverOfTheGroup()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old", "acme_older"))
			.Add(OWNER, DriverScopes.Definition("beta_os", "Other"))
			.RemoveGroup("ACME"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		foreach (string key in (string[])["acme_os", "acme_old", "acme_older"])
		{
			Assert.False(registry.IsSupported(key), key);
		}

		foreach (string key in (string[])["beta_os", "generic"])
		{
			Assert.True(registry.IsSupported(key), key);
		}
	}

	/// <summary>
	/// Verifies that a group that has no driver removes nothing and is information, and that the generic driver is not reached by the group it is in.
	/// </summary>
	[Fact]
	public void RemoveGroup_OfAnAbsentGroupOrTheGenericGroup_IsInformationAndRemovesNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.RemoveGroup("Nowhere").RemoveGroup("Generic"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.DRIVER, "Nowhere", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, "GoldBull.NetTiller.Core"),
				new FeatureFinding(FeatureSeams.DRIVER, "Generic", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, "GoldBull.NetTiller.Core"),
			],
			DriverScopes.Findings(services, FeatureSeams.DRIVER));
		Assert.True(registry.IsSupported("generic"));
		Assert.True(registry.IsSupported("terminal_server"));
	}

	/// <summary>
	/// Verifies that a group goes in the reverse order of its additions, so a driver that falls back to an earlier one of the group is gone before the fallback is cut, and no fallback is reported for a driver that goes
	/// anyway.
	/// </summary>
	[Fact]
	public void RemoveGroup_OfAGroupWhoseSecondDriverFallsBackToTheFirst_ReportsNoFallbackForADriverThatGoesAnyway()
	{
		// Arrange
		DriverDefinition first = new("Acme", new PlatformDescriptor { Name = "acme_base", Aliases = ["acme_old"], TemplatePlatform = "acme_old" }, static platform => new DescriptorDriver(platform));
		DriverDefinition second = new("Acme", new PlatformDescriptor { Name = "acme_next", TemplatePlatform = "acme_next", TemplateFallbackPlatforms = ["acme_old"] }, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.Add(OWNER, first).Add(OWNER, second).RemoveGroup("Acme"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_base"));
		Assert.False(registry.IsSupported("acme_old"));
		Assert.False(registry.IsSupported("acme_next"));
		Assert.Empty(DriverScopes.Findings(services, FeatureSeams.DRIVER));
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

	#region The opener and the credential domains

	/// <summary>
	/// Verifies that the callback runs before the opener returns, with the scope of the builder it was called on, and that the opener returns that builder.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_RunsTheCallbackAtOnceWithTheScopeOfTheBuilder()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder keyed = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		IDriversBuilder? seen = null;
		bool ran = false;

		// Act
		INetTillerBuilder returned = keyed.ConfigureDrivers(drivers =>
		{
			ran = true;
			seen = drivers;
		});

		// Assert
		Assert.True(ran);
		Assert.Same(keyed, returned);
		Assert.Same(services, seen!.Services);
		Assert.Equal("lab", seen.Name);
	}

	/// <summary>
	/// Verifies that an exception of the callback reaches the caller unchanged, at the call and not when the registry is first resolved, and that what the callback did before it threw stays done.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WhenTheCallbackThrows_ThrowsAtTheCallAndKeepsWhatWasDone()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		InvalidOperationException boom = new("boom");

		// Act
		InvalidOperationException caught = Assert.Throws<InvalidOperationException>(() => builder.ConfigureDrivers(drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("acme_os"));
			throw boom;
		}));

		// Assert
		Assert.Same(boom, caught);
		Assert.True(DriverScopes.RegistryOf(services).IsSupported("acme_os"));
	}

	/// <summary>
	/// Verifies that the verbs apply in the order they are called, across callbacks and across builders: a driver that is removed and added again is there, and one that is added and removed is not.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_AppliesTheVerbsInCallOrderAcrossBuilders()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder first = services.AddNetTillerWithoutDefaultRecords();
		INetTillerBuilder lab = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab");
		_ = first.ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("kept_os")).Add(OWNER, DriverScopes.Definition("gone_os")));
		_ = lab.ConfigureDrivers(static drivers => drivers.Remove(OWNER, "gone_os").Remove(OWNER, "kept_os"));
		_ = first.ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("kept_os")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.True(registry.IsSupported("kept_os"));
		Assert.False(registry.IsSupported("gone_os"));
		Assert.Equal(
			[
				(FeatureAction.Added, "kept_os", null),
				(FeatureAction.Added, "gone_os", null),
				(FeatureAction.Removed, "gone_os", "lab"),
				(FeatureAction.Removed, "kept_os", "lab"),
				(FeatureAction.Added, "kept_os", null),
			],
			catalog.History.Where(static record => record.Seam == FeatureSeams.DRIVER).Select(static record => (record.Action, record.Key, record.Domain)));
	}

	/// <summary>
	/// Verifies that a driver verb called from the builder of a credential domain is information that it applies to every domain, and that the driver is there for every domain.
	/// </summary>
	[Fact]
	public void Add_FromAKeyedBuilder_IsInformationThatItAppliesToEveryDomain()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords();
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_os", "lab", FeatureSeverity.Information, EVERY_DOMAIN, OWNER), Assert.Single(catalog.Findings));
		Assert.True(catalog.Has(FeatureSeams.DRIVER, "acme_os", null));
		Assert.True(catalog.Has(FeatureSeams.DRIVER, "acme_os", "other"));
	}

	/// <summary>
	/// Verifies that the registry is built when it is first resolved: a verb that is called after that is recorded but not seen by the registry.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_AfterTheRegistryWasResolved_IsNotSeenByIt()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("early_os")));
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		_ = new DriversBuilder(services, null).Add(OWNER, DriverScopes.Definition("late_os"));

		// Assert
		Assert.Same(registry, provider.GetRequiredService<DeviceDriverRegistry>());
		Assert.True(registry.IsSupported("early_os"));
		Assert.False(registry.IsSupported("late_os"));
	}

	/// <summary>
	/// Verifies that the opener refuses a missing builder and a missing callback.
	/// </summary>
	[Fact]
	public void ConfigureDrivers_WithoutABuilderOrACallback_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		Assert.Equal("builder", Assert.Throws<ArgumentNullException>(() => NetTillerBuilderExtensions.ConfigureDrivers(null!, static _ => { })).ParamName);
		Assert.Equal("configure", Assert.Throws<ArgumentNullException>(() => builder.ConfigureDrivers(null!)).ParamName);
	}

	/// <summary>
	/// Verifies that a driver verb is a recorded operation, so a registry that the application registered, which is used as it is, makes the options fail with the number of operations that it leaves unused.
	/// </summary>
	[Fact]
	public void Add_WithARegistryTheApplicationRegistered_FailsTheOptionsWithTheNumberOfUnusedOperations()
	{
		// Arrange
		ServiceCollection services = new();
		services.AddSingleton(AllDrivers.Registry);
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os")).RemoveDriver("acme_os"));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		Assert.Equal(["2 driver operation(s) were recorded, but the DeviceDriverRegistry in this container was registered by the application and is used as it is, so none of them applies. Remove that registration, or build that registry with the same drivers."], failure.Failures);
		Assert.Same(AllDrivers.Registry, provider.GetRequiredService<DeviceDriverRegistry>());
	}

	#endregion
}
