// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of what removing a driver takes with it: the aliases that point at it, the template fallbacks that name it, the platform extensions and the detection signatures attached to it, the file-transfer command set that
/// no other driver names, and its config family. Whoever attached the data, it goes; each thing that another owner attached is reported as information that carries the key of the thing and its owner; a driver that is
/// added again later has none of it back.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverCascadeTests
{
	private const string OWNER = DriverScopes.OWNER;

	private const string OTHER = DriverScopes.OTHER_OWNER;

	private const string CORE = "GoldBull.NetTiller.Core";

	private const string FIRST_KEY = "acme.first";

	// The fixed texts, written out here so that a change of the wording is a deliberate change of this test.
	private const string ALIAS_WENT = "The alias pointed at a driver that was removed, so it was removed with it.";

	private const string EXTENSION_WENT = "The platform extension was attached to a driver that was removed, so it was removed with it.";

	private const string SIGNATURE_WENT = "The detection signature was attached to a driver that was removed, so it was removed with it.";

	private const string COMMAND_SET_WENT = "The file-transfer command set was named only by a driver that was removed, so it was removed with it.";

	private const string FALLBACK_WENT = "A template fallback of this driver named a platform that was removed, so the fallback was removed.";

	private static readonly DetectionSignature _signature = new() { Command = "show version", Pattern = "Acme OS", Priority = 90 };

	private static readonly DetectionSignature _ownSignature = new() { Command = "show version", Pattern = "Acme OS described", Priority = 80 };

	// Two drivers of the tests' own making, as a vendor package may hold them: the second one falls back, for its templates, to the template platform that the first one answers to under an alias.
	private static readonly DriverDefinition _baseDriver = new("Acme", new PlatformDescriptor { Name = "acme_base", Aliases = ["acme_old"], TemplatePlatform = "acme_old" }, static platform => new DescriptorDriver(platform));

	private static readonly DriverDefinition _fallingBackDriver = new("Acme", new PlatformDescriptor { Name = "acme_next", TemplatePlatform = "acme_next", TemplateFallbackPlatforms = ["acme_old"] }, static platform => new DescriptorDriver(platform));

	private static List<FeatureFinding> Information(ServiceCollection services) =>
		[.. DriverScopes.CatalogOf(services).Findings.Where(static finding => finding.Severity == FeatureSeverity.Information)];

	#region Aliases

	/// <summary>
	/// Verifies that the aliases of a description go with the driver, and so does an alias that was added by name, whoever added it: it is reported as information that carries the key of the alias and the owner that added it,
	/// and its removal is recorded.
	/// </summary>
	[Fact]
	public void Remove_ADriver_RemovesTheAliasesThatPointAtIt()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old"))
			.AddAlias("lab_acme", "acme_os")
			.AddAlias("lab_old", "acme_old")
			.Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		foreach (string key in (string[])["acme_os", "acme_old", "lab_acme", "lab_old"])
		{
			Assert.False(registry.IsSupported(key), key);
		}

		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.lab_acme", null, FeatureSeverity.Information, ALIAS_WENT, CORE),
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.lab_old", null, FeatureSeverity.Information, ALIAS_WENT, CORE),
			],
			Information(services));
		Assert.Empty(catalog.Effective);
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "alias.lab_acme", FeatureAction.Removed, FeatureScope.Container, null, OWNER), catalog.History);
	}

	/// <summary>
	/// Verifies that an alias that a host added to a driver of the library goes when the driver is removed, with the aliases the description lists, and that removing it by the owner that added it is no foreign dependent.
	/// </summary>
	[Fact]
	public void Remove_ADriverOfTheLibrary_RemovesAHostAliasToItAndItsOwnAliases()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(CORE, DriverScopes.Definition("acme_os", "Acme", "acme_old"))
			.AddAlias("lab_acme", "acme_old")
			.RemoveDriver("acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("lab_acme"));
		Assert.False(registry.IsSupported("acme_old"));
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Empty(Information(services));
	}

	#endregion

	#region Template fallbacks

	/// <summary>
	/// Verifies that a driver whose description names a removed platform in its template fallbacks stops falling back to it, in the description the registry answers and in the driver the registry creates, that the
	/// description that the definition holds, which the registry shares, is not changed, and that the cut is reported as information that carries the key of the driver whose fallback it was and its owner, which is another package than the one that removes the platform.
	/// </summary>
	[Fact]
	public void Remove_APlatformANotherDriverFallsBackTo_CutsTheFallbackOfThatDriver()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, _baseDriver).Add(OTHER, _fallingBackDriver).Remove(OWNER, "acme_base"));
		DeviceDriverRegistry untouched = DriverScopes.RegistryOf(DriverScopes.Configure(static drivers => drivers.Add(OWNER, _baseDriver).Add(OTHER, _fallingBackDriver)));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Equal(["acme_next"], registry.Resolve("acme_next").GetTemplatePlatforms("acme_next"));
		Assert.Empty(DriverScopes.Read(registry, "acme_next").TemplateFallbackPlatforms);
		Assert.Equal(["acme_next", "acme_old"], untouched.Resolve("acme_next").GetTemplatePlatforms("acme_next"));
		Assert.Equal(["acme_old"], _fallingBackDriver.Platform.TemplateFallbackPlatforms);
		Assert.Equal(new FeatureFinding(FeatureSeams.DRIVER, "acme_next", null, FeatureSeverity.Information, FALLBACK_WENT, OTHER), Assert.Single(Information(services)));
	}

	/// <summary>
	/// Verifies that the fallbacks of a driver go with it, and that a fallback to a platform that stays is kept.
	/// </summary>
	[Fact]
	public void Remove_ADriverThatFallsBackToAnother_LeavesTheOtherAndItsOwnFallbacks()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.Add(OWNER, _baseDriver).Add(OWNER, _fallingBackDriver).Remove(OWNER, "acme_next"));
		DeviceDriverRegistry alone = DriverScopes.RegistryOf(DriverScopes.Configure(static drivers => drivers.Add(OWNER, _baseDriver)));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_next"));
		Assert.Equal(alone.Resolve("acme_base").GetTemplatePlatforms("acme_base"), registry.Resolve("acme_base").GetTemplatePlatforms("acme_base"));
		Assert.Equal(alone.Resolve("acme_old").GetTemplatePlatforms("acme_old"), registry.Resolve("acme_old").GetTemplatePlatforms("acme_old"));
		Assert.Equal(["acme_old"], registry.Resolve("acme_base").GetTemplatePlatforms("acme_base"));
		Assert.Empty(Information(services));
	}

	#endregion

	#region Platform extensions

	/// <summary>
	/// Verifies that the extensions attached to a platform go with its driver, whoever attached them, and that they are reported as information with their key and their owner.
	/// </summary>
	[Fact]
	public void Remove_ADriver_RemovesTheExtensionsAttachedToItsPlatform()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os", "Acme", "acme_old"))
			.Add(OWNER, DriverScopes.Definition("beta_os"))
			.AddPlatformExtension("acme_old", new StubExtension(FIRST_KEY))
			.AddPlatformExtension("beta_os", new StubExtension(FIRST_KEY))
			.Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.Empty(registry.VerifyExtensions());
		Assert.Contains(FIRST_KEY, DriverScopes.Read(registry, "beta_os").Extensions.Keys);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", null, FeatureSeverity.Information, EXTENSION_WENT, CORE), Assert.Single(Information(services)));
		Assert.DoesNotContain(DriverScopes.CatalogOf(services).Effective, static record => record.Key == "extension.acme_os.acme.first");
	}

	/// <summary>
	/// Verifies the rule that replaces "remove then add attaches again": a driver that is removed and added again does not get its attachments back. The alias, the extension and the signature that another owner attached went
	/// with the removal and were reported as information that names that owner, and the host attaches them again if it wants them.
	/// </summary>
	[Fact]
	public void Remove_ThenAddTheDriverAgain_DoesNotRestoreItsAttachments()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(OWNER, DriverScopes.Definition("acme_os"))
			.AddAlias("lab_acme", "acme_os")
			.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY))
			.AddDetectionSignature("acme_os", _signature)
			.Remove(OWNER, "acme_os")
			.Add(OWNER, DriverScopes.Definition("acme_os")));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		PlatformDescriptor platform = DriverScopes.Read(registry, "acme_os");

		// Assert
		Assert.True(registry.IsSupported("acme_os"));
		Assert.False(registry.IsSupported("lab_acme"));
		Assert.Empty(platform.Extensions);
		Assert.Empty(platform.Detection);
		Assert.Empty(registry.VerifyExtensions());
		Assert.Equal(
			[
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.lab_acme", null, FeatureSeverity.Information, ALIAS_WENT, CORE),
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", null, FeatureSeverity.Information, EXTENSION_WENT, CORE),
				new FeatureFinding(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Signature("acme_os", _signature), null, FeatureSeverity.Information, SIGNATURE_WENT, CORE),
			],
			Information(services).OrderBy(static finding => finding.Key, StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that an extension that was attached before its driver was added reaches the driver, and goes with it, so the order of the calls does not matter until the driver goes.
	/// </summary>
	[Fact]
	public void AddPlatformExtension_BeforeTheDriver_ReachesItAndGoesWithIt()
	{
		// Arrange
		ServiceCollection kept = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY)).Add(OWNER, DriverScopes.Definition("acme_os")));
		ServiceCollection removed = DriverScopes.Configure(static drivers => drivers.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY)).Add(OWNER, DriverScopes.Definition("acme_os")).Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry withDriver = DriverScopes.RegistryOf(kept);
		DeviceDriverRegistry withoutDriver = DriverScopes.RegistryOf(removed);

		// Assert
		Assert.Contains(FIRST_KEY, DriverScopes.Read(withDriver, "acme_os").Extensions.Keys);
		Assert.Empty(withDriver.VerifyExtensions());
		Assert.False(withoutDriver.IsSupported("acme_os"));
		Assert.Empty(withoutDriver.VerifyExtensions());
	}

	#endregion

	#region Command sets

	/// <summary>
	/// Verifies that a command set goes with the last driver that names it, is reported as information with its key and the owner that added it, and that a set that no driver names stays.
	/// </summary>
	[Fact]
	public void Remove_TheLastDriverThatNamesACommandSet_RemovesTheSet()
	{
		// Arrange
		PlainCommandSet named = new("acme_files");
		PlainCommandSet loose = new("loose_files");
		DriverDefinition driver = new("Acme", new PlatformDescriptor { Name = "acme_os", FileTransferPlatform = "acme_files" }, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.Add(OWNER, driver).AddFileTransferCommandSet(named).AddFileTransferCommandSet(loose).Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.TryGetFileTransferCommandSet("acme_files", out _));
		Assert.True(registry.TryGetFileTransferCommandSet("loose_files", out FileTransferCommandSet? kept));
		Assert.Same(loose, kept);
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.acme_files", null, FeatureSeverity.Information, COMMAND_SET_WENT, CORE), Assert.Single(Information(services)));
	}

	/// <summary>
	/// Verifies that a command set is reference counted: it stays while another driver names it, and goes with the last one. A set that a host added goes the same way.
	/// </summary>
	[Fact]
	public void Remove_ADriverWhileAnotherNamesTheSameSet_KeepsTheSetUntilTheLastGoes()
	{
		// Arrange
		PlainCommandSet acme = new("acme_files");
		DriverDefinition first = new("Acme", new PlatformDescriptor { Name = "acme_os", FileTransferPlatform = "acme_files" }, static platform => new DescriptorDriver(platform));
		DriverDefinition second = new("Acme", new PlatformDescriptor { Name = "beta_os", FileTransferPlatform = "acme_files" }, static platform => new DescriptorDriver(platform));
		ServiceCollection afterOne = DriverScopes.Configure(drivers => drivers.Add(OWNER, first).Add(OWNER, second).AddFileTransferCommandSet(acme).Remove(OWNER, "acme_os"));
		ServiceCollection afterBoth = DriverScopes.Configure(drivers => drivers.Add(OWNER, first).Add(OWNER, second).AddFileTransferCommandSet(acme).Remove(OWNER, "acme_os").Remove(OWNER, "beta_os"));

		// Act
		DeviceDriverRegistry one = DriverScopes.RegistryOf(afterOne);
		DeviceDriverRegistry both = DriverScopes.RegistryOf(afterBoth);

		// Assert
		Assert.True(one.TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? kept));
		Assert.Same(acme, kept);
		Assert.Empty(Information(afterOne));
		Assert.False(both.TryGetFileTransferCommandSet("acme_files", out _));
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.acme_files", null, FeatureSeverity.Information, COMMAND_SET_WENT, CORE), Assert.Single(Information(afterBoth)));
	}

	/// <summary>
	/// Verifies that updating the factory of a driver is not a removal: the command set it names stays, and so do the aliases and extensions attached to it.
	/// </summary>
	[Fact]
	public void Update_ADriver_KeepsEverythingThatHangsOnIt()
	{
		// Arrange
		bool created = false;
		DriverDefinition driver = new("Acme", new PlatformDescriptor { Name = "acme_os", FileTransferPlatform = "acme_files" }, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers
			.Add(OWNER, driver)
			.AddFileTransferCommandSet(new PlainCommandSet("acme_files"))
			.AddAlias("lab_acme", "acme_os")
			.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY))
			.Update(OWNER, "acme_os", definition => definition with { Factory = platform => { created = true; return new DescriptorDriver(platform); } }));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);
		DeviceDriver resolved = registry.Resolve("lab_acme");

		// Assert
		Assert.True(created);
		Assert.IsType<DescriptorDriver>(resolved);
		Assert.True(registry.TryGetFileTransferCommandSet("acme_files", out _));
		Assert.Contains(FIRST_KEY, DriverScopes.Read(registry, "acme_os").Extensions.Keys);
		Assert.Empty(Information(services));
	}

	#endregion

	#region Config families and detection signatures

	/// <summary>
	/// Verifies that the config family of a removed driver goes with it: the table the container's normalizer reads resolves the removed platform to every family, and a platform that stays keeps its own.
	/// </summary>
	[Fact]
	public void Remove_ADriver_TakesItsConfigFamilyWithIt()
	{
		// Arrange
		DriverDefinition acme = new("Acme", new PlatformDescriptor { Name = "acme_os", ConfigFamily = ConfigFamilyId.FromName("acme_os") }, static platform => new DescriptorDriver(platform));
		DriverDefinition beta = new("Acme", new PlatformDescriptor { Name = "beta_os", ConfigFamily = ConfigFamilyId.FromName("beta_os") }, static platform => new DescriptorDriver(platform));
		ServiceCollection untouched = DriverScopes.Configure(drivers => drivers.Add(OWNER, acme).Add(OWNER, beta));
		ServiceCollection removed = DriverScopes.Configure(drivers => drivers.Add(OWNER, acme).Add(OWNER, beta).Remove(OWNER, "acme_os"));

		// Act
		ConfigFamilyId before = ConfigFamilyTable.For(DriverScopes.RegistryOf(untouched)).Resolve("acme_os");
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(removed);
		ConfigFamilyTable table = ConfigFamilyTable.For(registry);

		// Assert
		Assert.Equal(ConfigFamilyId.FromName("acme_os"), before);
		Assert.Equal(ConfigFamilyId.All, table.Resolve("acme_os"));
		Assert.Equal(ConfigFamilyId.FromName("beta_os"), table.Resolve("beta_os"));
	}

	/// <summary>
	/// Verifies that the detection signatures of a removed driver go with it, those of its description and those that were added by name, and that the added ones are reported with their key and their owner.
	/// </summary>
	[Fact]
	public void Remove_ADriver_TakesItsDetectionSignaturesWithIt()
	{
		// Arrange
		DriverDefinition driver = new("Acme", new PlatformDescriptor { Name = "acme_os", Detection = [_ownSignature] }, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.Add(OWNER, driver).AddDetectionSignature("acme_os", _signature).Remove(OWNER, "acme_os"));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.False(registry.IsSupported("acme_os"));
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, DriverFeatureKeys.Signature("acme_os", _signature), null, FeatureSeverity.Information, SIGNATURE_WENT, CORE), Assert.Single(Information(services), static finding => finding.Text == SIGNATURE_WENT));
		Assert.DoesNotContain(
			registry.DeviceTypes,
			key => registry.TryGetPlatform(key, out PlatformDescriptor? platform) && (platform.Detection.Contains(_signature) || platform.Detection.Contains(_ownSignature)));
	}

	#endregion

	#region Who the dependents are reported for

	/// <summary>
	/// Verifies that a dependent that the actor itself attached is not reported: information is for what another owner attached.
	/// </summary>
	[Fact]
	public void Remove_ByTheOwnerOfTheDependents_ReportsNothing()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers
			.Add(CORE, DriverScopes.Definition("acme_os"))
			.AddAlias("lab_acme", "acme_os")
			.AddPlatformExtension("acme_os", new StubExtension(FIRST_KEY))
			.RemoveDriver("acme_os"));

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Empty(catalog.Findings);
		Assert.Empty(catalog.Effective);
	}

	#endregion
}
