// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of the verbs that attach data to a driver: aliases, file-transfer command sets, platform extensions and detection signatures. They check the arguments at the call, apply the data in the registry of the container,
/// and write the records and the findings that the severity rules ask for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverPlatformDataTests
{
	private const string OWNER = DriverScopes.OWNER;

	private const string CORE = "GoldBull.NetTiller.Core";

	private const string FIRST_KEY = "acme.first";

	// The fixed texts, written out here so that a change of the wording is a deliberate change of this test.
	private const string OTHER_VALUE = "The item is there with another value, so this call changed nothing. Update it to change it.";

	private const string ALIAS_NAME_TAKEN = "The name of the alias is taken by a driver, by an alias of a driver or by another alias, so the alias was not added.";

	private const string DESCRIPTION_HOLDS_KEY = "The description of the platform holds an entry under this key, so this call changed nothing. Update the extension to replace the entry.";

	private const string NO_DRIVER = "No driver is registered for the platform, so the signature was not added.";

	private const string NOTHING_TO_REMOVE = "There was nothing to remove.";

	private const string NOTHING_TO_UPDATE = "There was nothing to update, so this call changed nothing.";

	private static readonly DetectionSignature _signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static NetTillerOptions OptionsOf(ServiceProvider provider) => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value;

	private static string ValueOf(PlatformDescriptor platform) => Assert.IsType<StubExtension>(platform.Extensions[FIRST_KEY]).Value;

	private static IHost HostWith(Action<IServiceCollection> register)
	{
		IConfiguration configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["NetTiller:Host"] = "device.example.com" }).Build();
		return Host.CreateDefaultBuilder()
			.ConfigureServices((context, services) =>
			{
				_ = services.AddSingleton(configuration);
				register(services);
			})
			.Build();
	}

	#region Aliases

	/// <summary>
	/// Verifies that an alias resolves like its target, and that the add is recorded under the key of the alias.
	/// </summary>
	[Fact]
	public void AddAlias_ToABuiltInDriver_ResolvesLikeTheTarget()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.AddAlias("lab_generic", "generic"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.IsType<TerminalServerDriver>(registry.Resolve("lab_generic"));
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "alias.lab_generic", FeatureAction.Added, FeatureScope.Container, null, CORE), Assert.Single(DriverScopes.CatalogOf(services).Effective));
	}

	/// <summary>
	/// Verifies that an alias to a device type that is not registered is refused at the call, with the exception that has always been raised for it.
	/// </summary>
	[Fact]
	public void AddAlias_ToADeviceTypeThatIsNotRegistered_ThrowsAtTheCall()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		builder.ConfigureDrivers(static drivers =>
		{
			_ = Assert.Throws<DeviceUnsupportedException>(() => drivers.AddAlias("lab_generic", "nowhere_os"));
			Assert.Equal("alias", Assert.Throws<ArgumentException>(() => drivers.AddAlias(" ", "generic")).ParamName);
			Assert.Equal("alias", Assert.Throws<ArgumentException>(() => drivers.AddAlias("not a name", "generic")).ParamName);
			Assert.Equal("existingDeviceType", Assert.Throws<ArgumentException>(() => drivers.AddAlias("lab_generic", "")).ParamName);
		});
		Assert.Empty(DriverScopes.CatalogOf(services).History);
	}

	/// <summary>
	/// Verifies that adding the same alias for the same target again changes nothing, that an alias whose name is taken is a problem, and that the same alias for another target is a problem that says to update.
	/// </summary>
	[Fact]
	public void AddAlias_AgainOrWithATakenName_IsIdempotentOrAProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("beta_os"))
			.Add(OWNER, DriverScopes.Definition("gamma_os"))
			.AddAlias("lab_generic", "generic")
			.AddAlias("lab_generic", "generic")
			.AddAlias("beta_lab", "beta_os")
			.AddAlias("lab_generic", "gamma_os")
			.AddAlias("terminal_server", "beta_os")
			.AddAlias("beta_os", "generic"));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.lab_generic", null, FeatureSeverity.Problem, OTHER_VALUE, CORE),
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.terminal_server", null, FeatureSeverity.Problem, ALIAS_NAME_TAKEN, CORE),
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.beta_os", null, FeatureSeverity.Problem, ALIAS_NAME_TAKEN, CORE),
			],
			catalog.Findings);
		Assert.Equal(["alias.lab_generic", "alias.beta_lab"], catalog.Effective.Where(static record => record.Seam == FeatureSeams.PLATFORM_DATA).Select(static record => record.Key));
		Assert.IsType<TerminalServerDriver>(DriverScopes.RegistryOf(services).Resolve("lab_generic"));
	}

	/// <summary>
	/// Verifies that an alias that was added is removed by its name, that the removal of an alias that is not there is information, and that an alias the description of a driver lists is not an alias that was added.
	/// </summary>
	[Fact]
	public void RemoveAlias_OfAnAddedAliasOrAnAbsentOne_RemovesOrIsInformation()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.AddAlias("lab_generic", "generic").RemoveAlias("lab_generic").RemoveAlias("lab_generic").RemoveAlias("terminal_server"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("lab_generic"));
		Assert.True(registry.IsSupported("terminal_server"));
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.lab_generic", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, CORE),
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.terminal_server", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, CORE),
			],
			DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA));
	}

	#endregion

	#region File-transfer command sets

	/// <summary>
	/// Verifies that a command set is held by the registry under its name, that adding the same instance again, or a new instance of the same type with the same name and settings, changes nothing and is no finding (a verb
	/// that creates its command set on each call is called once for each credential domain), and that a command set of other settings under the name is a problem that says to update.
	/// </summary>
	[Fact]
	public void AddFileTransferCommandSet_ByName_IsHeldAndIdempotent()
	{
		// Arrange
		PlainCommandSet acme = new("acme_files");
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.AddFileTransferCommandSet(acme).AddFileTransferCommandSet(acme).AddFileTransferCommandSet(new PlainCommandSet("acme_files")).AddFileTransferCommandSet(new PlainCommandSet("acme_files", "flash")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.True(registry.TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? held));
		Assert.Same(acme, held);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.acme_files", null, FeatureSeverity.Problem, OTHER_VALUE, CORE), Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA)));
		Assert.Single(DriverScopes.CatalogOf(services).History, static record => record.Action == FeatureAction.Added);
	}

	/// <summary>
	/// Verifies that a command set is replaced by removing it and adding another under the name, and that removing a set that is not there is information.
	/// </summary>
	[Fact]
	public void RemoveFileTransferCommandSet_ThenAdd_ReplacesTheSet()
	{
		// Arrange
		PlainCommandSet package = new("acme_files");
		PlainCommandSet own = new("acme_files", "flash");
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.AddFileTransferCommandSet(package).RemoveFileTransferCommandSet("acme_files").AddFileTransferCommandSet(own).RemoveFileTransferCommandSet("nowhere"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.True(registry.TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? held));
		Assert.Same(own, held);
		Assert.False(registry.TryGetFileTransferCommandSet("linux", out _));
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.nowhere", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, CORE), Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA)));
	}

	/// <summary>
	/// Verifies that the arguments of the command set verbs are checked at the call.
	/// </summary>
	[Fact]
	public void AddFileTransferCommandSet_WithoutACommandSetOrAName_Throws()
	{
		// Arrange
		INetTillerBuilder builder = new ServiceCollection().AddNetTillerWithoutDefaultRecords();

		// Act and Assert
		builder.ConfigureDrivers(static drivers =>
		{
			Assert.Equal("commandSet", Assert.Throws<ArgumentNullException>(() => drivers.AddFileTransferCommandSet(null!)).ParamName);
			Assert.Equal("commandSet", Assert.Throws<ArgumentException>(() => drivers.AddFileTransferCommandSet(new PlainCommandSet(" "))).ParamName);
			Assert.Equal("name", Assert.Throws<ArgumentException>(() => drivers.RemoveFileTransferCommandSet(" ")).ParamName);
		});
	}

	#endregion

	#region Platform extensions

	/// <summary>
	/// Verifies that an extension attached to a built-in platform is shown by the registry of the container under every key of the platform, that the shared built-in registry is not touched, and that the options are valid.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_ToABuiltInPlatform_IsShownByTheRegistryOfTheContainerOnly()
	{
		// Arrange
		StubExtension extension = new(FIRST_KEY);
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.AddPlatformExtension("generic", extension));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Assert
		Assert.NotSame(DeviceDriverRegistry.Default, registry);
		Assert.Same(extension, DriverScopes.Read(registry, "generic").Extensions[FIRST_KEY]);
		Assert.Same(extension, DriverScopes.Read(registry, "terminal_server").Extensions[FIRST_KEY]);
		Assert.Empty(DriverScopes.Read(DeviceDriverRegistry.Default, "generic").Extensions);
		Assert.Empty(registry.VerifyExtensions());
		Assert.NotNull(OptionsOf(provider));
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.generic.acme.first", FeatureAction.Added, FeatureScope.Container, null, CORE), Assert.Single(provider.GetRequiredService<FeatureCatalog>().Effective));
	}

	/// <summary>
	/// Verifies that an extension reaches a driver that is added before or after it, by the name or by an alias.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_BeforeOrAfterTheDriver_ReachesTheDriver()
	{
		// Arrange
		ServiceCollection first = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY, "first")).Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old")));
		ServiceCollection second = DriverScopes.Configure(static drivers => drivers.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old")).AddPlatformExtension("acme_old", new StubExtension(FIRST_KEY, "second")));
		ServiceCollection third = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("acme_old", new StubExtension(FIRST_KEY, "third")).Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old")));

		// Act
		DeviceDriverRegistry one = DriverScopes.RegistryOf(first);
		DeviceDriverRegistry two = DriverScopes.RegistryOf(second);
		DeviceDriverRegistry three = DriverScopes.RegistryOf(third);

		// Assert
		Assert.Equal("first", ValueOf(DriverScopes.Read(one, "acme_os")));
		Assert.Equal("second", ValueOf(DriverScopes.Read(two, "acme_os")));
		Assert.Equal("third", ValueOf(DriverScopes.Read(three, "acme_old")));
		Assert.Empty(one.VerifyExtensions());
		Assert.Empty(two.VerifyExtensions());
		Assert.Empty(three.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that equal data attached from the default domain and from keyed domains is not a conflict though the registry is one for all of them, and that it is information that the call applies to every domain.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_EqualValuesFromSeveralDomains_AreNoConflict()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTillerWithoutDefaultRecords().ConfigureDrivers(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "same")));
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "lab").ConfigureDrivers(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "same")));
		_ = services.AddNetTillerWithoutDefaultRecords(serviceKey: "edge").ConfigureDrivers(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "same")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions unnamed = OptionsOf(provider);
		NetTillerOptions lab = provider.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab");

		// Assert
		Assert.NotNull(unnamed);
		Assert.NotNull(lab);
		Assert.Empty(provider.GetRequiredService<DeviceDriverRegistry>().VerifyExtensions());
		Assert.Equal("same", ValueOf(DriverScopes.Read(provider.GetRequiredService<DeviceDriverRegistry>(), "generic")));
		Assert.DoesNotContain(provider.GetRequiredService<FeatureCatalog>().Findings, static finding => finding.Severity == FeatureSeverity.Problem);
	}

	/// <summary>
	/// Verifies that a different value for a key that holds one is a problem and changes nothing, so the options of the default domain and of a keyed one fail with the text of the problem, and the first value is the one in
	/// force; and that a value added once and then updated, with no second add, is sound and the update is the value in force.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_ADifferentValueForAKeyThatHoldsOne_FailsTheOptions()
	{
		// Arrange
		ServiceCollection conflicting = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one")).AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "two")));
		ServiceCollection chosen = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one")).UpdatePlatformExtension("generic", new StubExtension(FIRST_KEY, "three")));
		using ServiceProvider failing = conflicting.BuildServiceProvider();
		using ServiceProvider sound = chosen.BuildServiceProvider();

		// Act
		OptionsValidationException unnamed = Assert.Throws<OptionsValidationException>(() => OptionsOf(failing));
		OptionsValidationException named = Assert.Throws<OptionsValidationException>(() => failing.GetRequiredService<IOptionsMonitor<NetTillerOptions>>().Get("lab"));

		// Assert
		string message = $"NetTiller feature problem on the seam 'platform-data' (key 'extension.generic.acme.first'): {OTHER_VALUE}";
		Assert.Equal(message, Assert.Single(unnamed.Failures));
		Assert.Equal(message, Assert.Single(named.Failures));
		Assert.Equal("one", ValueOf(DriverScopes.Read(failing.GetRequiredService<DeviceDriverRegistry>(), "generic")));
		_ = Assert.Throws<OptionsValidationException>(failing.GetRequiredService<INetTillerClient>);
		Assert.NotNull(sound.GetRequiredService<INetTillerClient>());
		Assert.Equal("three", ValueOf(DriverScopes.Read(sound.GetRequiredService<DeviceDriverRegistry>(), "generic")));
	}

	/// <summary>
	/// Verifies that an update made after a conflicting add changes the value in force and settles the conflict: the host chose a value, so the options no longer fail with the problem of the add, while the catalog
	/// still lists the finding as part of the history. A conflict that no update followed keeps failing the options.
	/// </summary>
	[Fact]
	public void UpdatePlatformExtension_AfterAConflictingAdd_ChangesTheValueAndSettlesTheProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one"))
			.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "two"))
			.UpdatePlatformExtension("generic", new StubExtension(FIRST_KEY, "three")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		NetTillerOptions options = OptionsOf(provider);

		// Assert
		Assert.NotNull(options);
		Assert.Equal("three", ValueOf(DriverScopes.Read(provider.GetRequiredService<DeviceDriverRegistry>(), "generic")));
		Assert.Equal(OTHER_VALUE, Assert.Single(provider.GetRequiredService<FeatureCatalog>().Findings).Text);
	}

	/// <summary>
	/// Verifies, as the control of the test above, that a conflicting add that no update of its key follows keeps failing the options.
	/// </summary>
	[Fact]
	public void UpdatePlatformExtension_OfAnotherKey_DoesNotSettleAConflictingAdd()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one"))
			.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "two"))
			.AddPlatformExtension("generic", new StubExtension("acme.second", "x"))
			.UpdatePlatformExtension("generic", new StubExtension("acme.second", "y")));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider));

		// Assert
		Assert.Equal($"NetTiller feature problem on the seam 'platform-data' (key 'extension.generic.acme.first'): {OTHER_VALUE}", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that updating an extension replaces the value that was attached, records an update, and that updating a key that holds no value is a problem and attaches nothing.
	/// </summary>
	[Fact]
	public void UpdatePlatformExtension_ReplacesTheAttachedValue_AndAnAbsentKeyIsAProblem()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("beta_os"))
			.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "package"))
			.UpdatePlatformExtension("generic", new StubExtension(FIRST_KEY, "host"))
			.UpdatePlatformExtension("beta_os", new StubExtension("acme.second")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Equal("host", ValueOf(DriverScopes.Read(registry, "generic")));
		Assert.Empty(DriverScopes.Read(registry, "beta_os").Extensions);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.beta_os.acme.second", null, FeatureSeverity.Problem, NOTHING_TO_UPDATE, CORE), Assert.Single(catalog.Findings));
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.generic.acme.first", FeatureAction.Updated, FeatureScope.Container, null, CORE), catalog.History);
	}

	/// <summary>
	/// Verifies that an entry the description of a platform holds under a key is not replaced by an add, which is a problem that says to update, and that the update replaces it and wins over the entry of the description.
	/// </summary>
	[Fact]
	public void UpdatePlatformExtension_ForAKeyTheDescriptionHolds_ReplacesTheEntryWhereAnAddIsAProblem()
	{
		// Arrange
		PlatformDescriptor own = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new StubExtension(FIRST_KEY, "own")).WithExtension(new StubExtension("acme.second", "own"));
		DriverDefinition definition = new("Acme", own, static platform => new DescriptorDriver(platform));
		ServiceCollection added = DriverScopes.Configure(drivers => drivers.Add(OWNER, definition).AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY, "attached")));
		ServiceCollection updated = DriverScopes.Configure(drivers => drivers.Add(OWNER, definition).UpdatePlatformExtension("acme_os", new StubExtension(FIRST_KEY, "replaced")));

		// Act
		PlatformDescriptor unchanged = DriverScopes.Read(DriverScopes.RegistryOf(added), "acme_os");
		PlatformDescriptor replaced = DriverScopes.Read(DriverScopes.RegistryOf(updated), "acme_os");

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", null, FeatureSeverity.Problem, DESCRIPTION_HOLDS_KEY, CORE), Assert.Single(DriverScopes.Findings(added, FeatureSeams.PLATFORM_DATA)));
		Assert.Equal("own", ValueOf(unchanged));
		Assert.Equal("replaced", ValueOf(replaced));
		Assert.Equal("own", Assert.IsType<StubExtension>(replaced.Extensions["acme.second"]).Value);
		Assert.Equal("own", ValueOf(own));
	}

	/// <summary>
	/// Verifies that removing an extension removes the attached value, and the entry the description holds under the key too, that other entries stay, and that a key that holds no value is information.
	/// </summary>
	[Fact]
	public void RemovePlatformExtension_RemovesTheAttachedValueAndTheEntryOfTheDescription()
	{
		// Arrange
		PlatformDescriptor own = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new StubExtension(FIRST_KEY, "own")).WithExtension(new StubExtension("acme.second", "own"));
		DriverDefinition definition = new("Acme", own, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers
			.Add(OWNER, definition)
			.Add(OWNER, DriverScopes.Definition("beta_os"))
			.AddPlatformExtension("generic", new StubExtension(FIRST_KEY))
			.RemovePlatformExtension("generic", FIRST_KEY)
			.RemovePlatformExtension("acme_os", FIRST_KEY)
			.RemovePlatformExtension("beta_os", FIRST_KEY));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Empty(DriverScopes.Read(registry, "generic").Extensions);
		Assert.Equal(["acme.second"], DriverScopes.Read(registry, "acme_os").Extensions.Keys);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.beta_os.acme.first", null, FeatureSeverity.Information, NOTHING_TO_REMOVE, CORE), Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA)));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an extension attached to a platform no driver is registered under fails the validation of the options, so a mistyped platform is not silently lost.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_ToAPlatformNoDriverIsRegisteredUnder_FailsTheValidationOfTheOptions()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY)));
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => OptionsOf(provider));

		// Assert
		Assert.Equal("The extension 'acme.first' is attached to the platform 'acme_os', which no driver of the registry is registered under.", Assert.Single(failure.Failures));
	}

	/// <summary>
	/// Verifies that a host that validates on start fails to start when a different value is added to a key that holds one, and starts when the extensions are sound.
	/// </summary>
	/// <returns>A task that completes when the checks are done.</returns>
	[Fact]
	public async Task ValidateOnStart_WithAConflictOfExtensions_FailsTheStartOfTheHostAndSoundOnesStartIt()
	{
		// Arrange
		using IHost conflicting = HostWith(static services => services
			.AddNetTillerWithoutDefaultRecords("NetTiller", validateOptionsOnStart: true)
			.ConfigureDrivers(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one")).AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "two"))));
		using IHost sound = HostWith(static services => services
			.AddNetTillerWithoutDefaultRecords("NetTiller", validateOptionsOnStart: true)
			.ConfigureDrivers(static drivers => drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY))));

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(async () => await conflicting.StartAsync(Ct));
		await sound.StartAsync(Ct);
		await sound.StopAsync(Ct);

		// Assert
		OptionsValidationException[] validations = failure is AggregateException aggregate ? [.. aggregate.InnerExceptions.OfType<OptionsValidationException>()] : [Assert.IsType<OptionsValidationException>(failure)];
		Assert.NotEmpty(validations);
		Assert.All(validations, static validation => Assert.Contains("platform-data", Assert.Single(validation.Failures), StringComparison.Ordinal));
		Assert.Contains(FIRST_KEY, DriverScopes.Read(sound.Services.GetRequiredService<DeviceDriverRegistry>(), "generic").Extensions.Keys);
	}

	/// <summary>
	/// Verifies that the arguments of the extension verbs are checked at the call, with the exceptions of the registry builder, and that a refused call records nothing.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_WithArgumentsThatAreNotValid_ThrowsAtTheCallAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		StubExtension extension = new(FIRST_KEY);
		int registered = services.Count;

		// Act and Assert
		builder.ConfigureDrivers(drivers =>
		{
			Assert.Equal("drivers", Assert.Throws<ArgumentNullException>(() => DriversBuilderExtensions.AddPlatformExtension(null!, "generic", extension)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentNullException>(() => drivers.AddPlatformExtension(null!, extension)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentException>(() => drivers.AddPlatformExtension(" ", extension)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentException>(() => drivers.UpdatePlatformExtension("Not A Platform", extension)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentException>(() => drivers.RemovePlatformExtension("Not A Platform", FIRST_KEY)).ParamName);
			Assert.Equal("extension", Assert.Throws<ArgumentNullException>(() => drivers.AddPlatformExtension("generic", null!)).ParamName);
			Assert.Equal("extension", Assert.Throws<ArgumentException>(() => drivers.AddPlatformExtension("generic", new StubExtension("Not-A-Key"))).ParamName);
			Assert.Equal("extensionKey", Assert.Throws<ArgumentException>(() => drivers.RemovePlatformExtension("generic", "Not-A-Key")).ParamName);
			ArgumentException invalid = Assert.Throws<ArgumentException>(() => drivers.UpdatePlatformExtension("generic", new StubExtension(FIRST_KEY) { Problems = ["Member[0]"] }));
			Assert.Contains("Extensions[acme.first].Member[0]: The stub is broken.", invalid.Message, StringComparison.Ordinal);
		});
		Assert.Equal(registered, services.Count);
		Assert.Empty(DriverScopes.CatalogOf(services).History);
	}

	#endregion

	#region Detection signatures

	/// <summary>
	/// Verifies that a signature added to a platform is part of the description the registry answers for every key of the platform, that adding it again changes nothing, and that the add is recorded.
	/// </summary>
	[Fact]
	public void AddDetectionSignature_ToAPlatform_IsPartOfItsDescription()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.AddDetectionSignature("terminal_server", _signature).AddDetectionSignature("generic", _signature));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Contains(_signature, DriverScopes.Read(registry, "generic").Detection);
		Assert.Single(DriverScopes.Read(registry, "terminal_server").Detection, _signature);
		Assert.DoesNotContain(_signature, DriverScopes.Read(DeviceDriverRegistry.Default, "generic").Detection);
		Assert.Equal(new FeatureRecord(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Signature("generic", _signature), FeatureAction.Added, FeatureScope.Container, null, CORE), Assert.Single(catalog.Effective));
		Assert.Empty(catalog.Findings);
	}

	/// <summary>
	/// Verifies that a signature for a platform that no driver is registered for is a problem and is not added, and that a signature that does not validate is refused at the call.
	/// </summary>
	[Fact]
	public void AddDetectionSignature_ForAnUnknownPlatformOrAnInvalidSignature_IsAProblemOrThrows()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();

		// Act
		builder.ConfigureDrivers(static drivers =>
		{
			_ = drivers.AddDetectionSignature("nowhere_os", _signature);
			Assert.Equal("signature", Assert.Throws<ArgumentException>(() => drivers.AddDetectionSignature("generic", new DetectionSignature { Command = "show version", Pattern = "(" })).ParamName);
			Assert.Equal("signature", Assert.Throws<ArgumentNullException>(() => drivers.AddDetectionSignature("generic", null!)).ParamName);
			Assert.Equal("platform", Assert.Throws<ArgumentException>(() => drivers.AddDetectionSignature("Not A Platform", _signature)).ParamName);
		});

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Signature("nowhere_os", _signature), null, FeatureSeverity.Problem, NO_DRIVER, CORE), Assert.Single(DriverScopes.CatalogOf(services).Findings));
		Assert.Empty(DriverScopes.CatalogOf(services).Effective);
	}

	/// <summary>
	/// Verifies that a signature that was added is removed by value, that the removal of one that is not there is information, and that the signatures of a description are not removed by this verb.
	/// </summary>
	[Fact]
	public void RemoveDetectionSignature_OfAnAddedSignatureOrAnAbsentOne_RemovesOrIsInformation()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.AddDetectionSignature("generic", _signature)
			.RemoveDetectionSignature("generic", new DetectionSignature { Command = "show version", Pattern = "Acme OS", Priority = 90 })
			.RemoveDetectionSignature("generic", new DetectionSignature { Command = "show version", Pattern = "Never added" }));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.DoesNotContain(_signature, DriverScopes.Read(registry, "generic").Detection);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Signature("generic", new DetectionSignature { Command = "show version", Pattern = "Never added" }), null, FeatureSeverity.Information, NOTHING_TO_REMOVE, CORE), Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA)));
	}

	#endregion
}
