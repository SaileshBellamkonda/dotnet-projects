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
public sealed partial class DriverPlatformDataTests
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
