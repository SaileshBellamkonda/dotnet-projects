// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// Tests of <see cref="DriverOperations"/> for what the verbs of <see cref="DriversBuilderExtensions"/> cannot show, because they all run under the owner of the library: the text of the finding when another package already
/// holds a data item with another value, the owner of an extension that was replaced and then removed, what makes two file-transfer command sets the same, and the longest name a platform may have.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverOperationsDataTests
{
	private const string OWNER = DriverScopes.OWNER;

	private const string OTHER = DriverScopes.OTHER_OWNER;

	private const string CORE = "GoldBull.NetTiller.Core";

	private const string FIRST_KEY = "acme.first";

	// The fixed texts, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_BY_ANOTHER = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	private const string OTHER_VALUE = "The item is there with another value, so this call changed nothing. Update it to change it.";

	#region Items that another package holds with another value

	/// <summary>
	/// Verifies that an alias of the library that another package adds for another driver is a problem that says another package added it, and that the problem is written for the package that came second.
	/// </summary>
	[Fact]
	public void AddAlias_ByAnotherPackageForAnotherDriver_IsAProblemThatNamesTheOtherPackage()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.Add(OWNER, DriverScopes.Definition("beta_os")).AddAlias("lab_generic", "generic");
			DriverOperations.AddAlias(drivers, OTHER, "lab_generic", "beta_os");
		});

		// Act
		FeatureFinding finding = Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA));

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "alias.lab_generic", null, FeatureSeverity.Problem, ADDED_BY_ANOTHER, OTHER), finding);
		Assert.IsType<TerminalServerDriver>(DriverScopes.RegistryOf(services).Resolve("lab_generic"));
	}

	/// <summary>
	/// Verifies that an extension that another package attaches with another value under a key that is held is a problem that says another package attached it, and that the value that was held stays in force.
	/// </summary>
	[Fact]
	public void AddExtension_ByAnotherPackageWithAnotherValue_IsAProblemThatNamesTheOtherPackage()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one"));
			DriverOperations.AddExtension(drivers, OTHER, "generic", new StubExtension(FIRST_KEY, "two"));
		});

		// Act
		FeatureFinding finding = Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA));
		PlatformDescriptor platform = DriverScopes.Read(DriverScopes.RegistryOf(services), "generic");

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "extension.generic.acme.first", null, FeatureSeverity.Problem, ADDED_BY_ANOTHER, OTHER), finding);
		Assert.Equal("one", Assert.IsType<StubExtension>(platform.Extensions[FIRST_KEY]).Value);
	}

	/// <summary>
	/// Verifies that an extension that another package attaches with the same value as the one that is held is no problem and no new record, whichever package attached the first.
	/// </summary>
	[Fact]
	public void AddExtension_ByAnotherPackageWithAnEqualValue_ChangesNothingAndIsNoFinding()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.AddPlatformExtension("generic", new StubExtension(FIRST_KEY, "one"));
			DriverOperations.AddExtension(drivers, OTHER, "generic", new StubExtension(FIRST_KEY, "one"));
		});

		// Act
		FeatureCatalog catalog = DriverScopes.CatalogOf(services);

		// Assert
		Assert.Empty(catalog.Findings);
		Assert.Equal(CORE, Assert.Single(catalog.History).Owner);
	}

	/// <summary>
	/// Verifies that a file-transfer command set that another package adds under the name of a set of another type is a problem that says another package added it, and that the set that was held stays.
	/// </summary>
	[Fact]
	public void AddCommandSet_ByAnotherPackageOfAnotherType_IsAProblemThatNamesTheOtherPackage()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers =>
		{
			_ = drivers.AddFileTransferCommandSet(new HashedCommandSet("acme_files", FileHashAlgorithm.Md5));
			DriverOperations.AddCommandSet(drivers, OTHER, new PlainCommandSet("acme_files"));
		});

		// Act
		FeatureFinding finding = Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA));
		bool found = DriverScopes.RegistryOf(services).TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? held);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.acme_files", null, FeatureSeverity.Problem, ADDED_BY_ANOTHER, OTHER), finding);
		Assert.True(found);
		Assert.IsType<HashedCommandSet>(held);
	}

	#endregion

	#region What makes two command sets the same

	/// <summary>
	/// Verifies that a command set of another type under the name of a held set is not the same set: it is a problem that says to update, and the set that was held is the one in force.
	/// </summary>
	[Fact]
	public void AddCommandSet_OfAnotherTypeUnderTheNameOfAHeldSet_IsAProblemAndTheHeldSetStays()
	{
		// Arrange
		ServiceCollection services = DriverScopes.Configure(static drivers => drivers.AddFileTransferCommandSet(new HashedCommandSet("acme_files", FileHashAlgorithm.Md5)).AddFileTransferCommandSet(new PlainCommandSet("acme_files")));

		// Act
		FeatureFinding finding = Assert.Single(DriverScopes.Findings(services, FeatureSeams.PLATFORM_DATA));
		bool found = DriverScopes.RegistryOf(services).TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? held);

		// Assert
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.acme_files", null, FeatureSeverity.Problem, OTHER_VALUE, CORE), finding);
		Assert.True(found);
		Assert.IsType<HashedCommandSet>(held);
		Assert.Equal(FeatureAction.Added, Assert.Single(DriverScopes.CatalogOf(services).History).Action);
	}

	/// <summary>
	/// Verifies that two command sets of one type and one name that differ in the hash algorithm they report are not the same set: the second is a problem and the first stays, while an equal set is added once and is no finding.
	/// </summary>
	[Fact]
	public void AddCommandSet_OfTheSameTypeAndNameWithAnotherHashAlgorithm_IsAProblemAndTheFirstStays()
	{
		// Arrange
		HashedCommandSet first = new("acme_files", FileHashAlgorithm.Md5);
		ServiceCollection equal = DriverScopes.Configure(drivers => drivers.AddFileTransferCommandSet(first).AddFileTransferCommandSet(new HashedCommandSet("acme_files", FileHashAlgorithm.Md5)));
		ServiceCollection different = DriverScopes.Configure(drivers => drivers.AddFileTransferCommandSet(first).AddFileTransferCommandSet(new HashedCommandSet("acme_files", FileHashAlgorithm.Sha256)));

		// Act
		bool found = DriverScopes.RegistryOf(different).TryGetFileTransferCommandSet("acme_files", out FileTransferCommandSet? held);

		// Assert
		Assert.Empty(DriverScopes.Findings(equal, FeatureSeams.PLATFORM_DATA));
		Assert.Equal(new FeatureFinding(FeatureSeams.PLATFORM_DATA, "command-set.acme_files", null, FeatureSeverity.Problem, OTHER_VALUE, CORE), Assert.Single(DriverScopes.Findings(different, FeatureSeams.PLATFORM_DATA)));
		Assert.True(found);
		Assert.Same(first, held);
	}

	#endregion

	#region An extension that was replaced and then removed

	/// <summary>
	/// Verifies that removing an extension for a key the description of the platform holds, after another package replaced it, leaves a removal that keeps the package that replaced the entry as its owner, while the removal itself
	/// is recorded for the package that asked for it.
	/// </summary>
	[Fact]
	public void RemoveExtension_OfAnEntryThatAnotherPackageReplaced_KeepsTheOwnerOfTheReplacementAndRemovesTheEntry()
	{
		// Arrange
		PlatformDescriptor own = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new StubExtension(FIRST_KEY, "own"));
		DriverDefinition definition = new("Acme", own, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			_ = drivers.Add(OWNER, definition);
			DriverOperations.UpdateExtension(drivers, OTHER, "acme_os", new StubExtension(FIRST_KEY, "replaced"));
			DriverOperations.RemoveExtension(drivers, OWNER, "acme_os", FIRST_KEY);
		});

		// Act
		DriverModel.ExtensionEntry entry = Assert.Single(DriverModel.Find(services)!.Extensions);
		PlatformDescriptor platform = DriverScopes.Read(DriverScopes.RegistryOf(services), "acme_os");

		// Assert
		Assert.Equal(new DriverModel.ExtensionEntry("acme_os", FIRST_KEY, null, OTHER), entry);
		Assert.Empty(platform.Extensions);
		Assert.Contains(new FeatureRecord(FeatureSeams.PLATFORM_DATA, "extension.acme_os.acme.first", FeatureAction.Removed, FeatureScope.Container, null, OWNER), DriverScopes.CatalogOf(services).History);
		Assert.Empty(DriverScopes.CatalogOf(services).Findings);
	}

	/// <summary>
	/// Verifies that removing an extension for a key the description holds, when no package replaced it, leaves a removal owned by the package that asked for the removal.
	/// </summary>
	[Fact]
	public void RemoveExtension_OfAnEntryOfTheDescription_IsOwnedByThePackageThatRemovedIt()
	{
		// Arrange
		PlatformDescriptor own = new PlatformDescriptor { Name = "acme_os" }.WithExtension(new StubExtension(FIRST_KEY, "own"));
		DriverDefinition definition = new("Acme", own, static platform => new DescriptorDriver(platform));
		ServiceCollection services = DriverScopes.Configure(drivers =>
		{
			_ = drivers.Add(OWNER, definition);
			DriverOperations.RemoveExtension(drivers, OTHER, "acme_os", FIRST_KEY);
		});

		// Act
		DriverModel.ExtensionEntry entry = Assert.Single(DriverModel.Find(services)!.Extensions);

		// Assert
		Assert.Equal(new DriverModel.ExtensionEntry("acme_os", FIRST_KEY, null, OTHER), entry);
		Assert.Empty(DriverScopes.Read(DriverScopes.RegistryOf(services), "acme_os").Extensions);
	}

	#endregion

	#region The name of a platform

	/// <summary>
	/// Verifies that a platform whose name is longer than a name of the feature model may be is refused at the call, with fixed text that does not quote the name, and that nothing is recorded: the descriptor accepts the name, but the
	/// feature log could not record the driver under it.
	/// </summary>
	[Fact]
	public void Add_WithAPlatformNameOver64Characters_ThrowsAtTheCallAndRecordsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		DriverDefinition tooLong = DriverScopes.Definition(new string('a', 65));

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureDrivers(drivers => drivers.Add(OWNER, tooLong)));

		// Assert
		Assert.Equal("driver", failure.ParamName);
		Assert.StartsWith("The name of the platform of a driver must be 1 to 64 letters, digits, dots, hyphens or underscores.", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(new string('a', 65), failure.Message, StringComparison.Ordinal);
		Assert.Empty(DriverScopes.CatalogOf(services).History);
	}

	/// <summary>
	/// Verifies that a change that gives a driver a platform name over 64 characters is refused with the same fixed text, naming the parameter of the change, and leaves the driver as it was.
	/// </summary>
	[Fact]
	public void Update_ToAPlatformNameOver64Characters_ThrowsAtTheCallAndLeavesTheDriver()
	{
		// Arrange
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTillerWithoutDefaultRecords();
		string tooLong = new('b', 65);

		// Act
		ArgumentException failure = Assert.Throws<ArgumentException>(() => builder.ConfigureDrivers(drivers => drivers.Update(OWNER, "generic", definition => definition with { Platform = definition.Platform with { Name = tooLong } })));

		// Assert
		Assert.Equal("change", failure.ParamName);
		Assert.StartsWith("The name of the platform of a driver must be 1 to 64 letters, digits, dots, hyphens or underscores.", failure.Message, StringComparison.Ordinal);
		Assert.True(DriverScopes.RegistryOf(services).IsSupported("generic"));
		Assert.Empty(DriverScopes.CatalogOf(services).History);
	}

	/// <summary>
	/// Verifies the bound: a platform name of exactly 64 characters is accepted and the driver is registered under it.
	/// </summary>
	[Fact]
	public void Add_WithAPlatformNameOf64Characters_RegistersTheDriver()
	{
		// Arrange
		string name = new('c', 64);
		ServiceCollection services = DriverScopes.Configure(drivers => drivers.Add(OWNER, DriverScopes.Definition(name)));

		// Act
		DeviceDriverRegistry registry = DriverScopes.RegistryOf(services);

		// Assert
		Assert.True(registry.IsSupported(name));
		Assert.Contains(new FeatureRecord(FeatureSeams.DRIVER, name, FeatureAction.Added, FeatureScope.Container, null, OWNER), DriverScopes.CatalogOf(services).Effective);
	}

	#endregion

	/// <summary>A command set of one type whose hash algorithm the test chooses, to tell apart two sets of one type and one name.</summary>
	/// <param name="name">The name of the command set.</param>
	/// <param name="algorithm">The hash algorithm the command set reports.</param>
	private sealed class HashedCommandSet(string name, FileHashAlgorithm algorithm) : FileTransferCommandSet
	{
		private readonly PlainCommandSet _inner = new(name);

		public override string Name => _inner.Name;

		public override FileHashAlgorithm HashAlgorithm => algorithm;

		public override string? DefaultFileSystem => _inner.DefaultFileSystem;

		public override void ValidateFileSystem(string fileSystem) => _inner.ValidateFileSystem(fileSystem);

		public override void ValidateRemotePath(string remotePath) => _inner.ValidateRemotePath(remotePath);

		public override RemoteLocation Split(string remotePath) => _inner.Split(remotePath);

		public override string Join(string fileSystem, string path) => _inner.Join(fileSystem, path);

		public override Task<string> DetectFileSystemAsync(DeviceSession session, CancellationToken cancellationToken) => _inner.DetectFileSystemAsync(session, cancellationToken);

		public override Task<bool> FileExistsAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => _inner.FileExistsAsync(session, fullPath, cancellationToken);

		public override Task<long> GetFileSizeAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => _inner.GetFileSizeAsync(session, fullPath, cancellationToken);

		public override Task<long> GetFreeSpaceAsync(DeviceSession session, string fileSystem, string fullPath, CancellationToken cancellationToken) => _inner.GetFreeSpaceAsync(session, fileSystem, fullPath, cancellationToken);

		public override Task<string> GetRemoteHashAsync(DeviceSession session, string fullPath, CancellationToken cancellationToken) => _inner.GetRemoteHashAsync(session, fullPath, cancellationToken);
	}
}
