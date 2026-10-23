// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the extensions that a registry attaches to the platforms of its drivers: the overlay that <see cref="DeviceDriverRegistry.TryGetPlatform"/> applies when it reads, the precedence between the entries,
/// the copies a builder makes, and the problems <see cref="DeviceDriverRegistry.VerifyExtensions"/> reports.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceDriverRegistryExtensionTests
{
	private const string FIRST_KEY = "acme.first";

	private static readonly PlatformDescriptor _acme = new() { Name = "acme_os", Aliases = ["acme_legacy"] };

	private static readonly PlatformDescriptor _other = new() { Name = "other_os" };

	private static DeviceDriverRegistryBuilder Builder() =>
		DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", static () => new DescriptorDriver(_acme))
			.AddAlias("acme_legacy", "acme_os")
			.Add("other_os", static () => new DescriptorDriver(_other));

	private static PlatformDescriptor Read(DeviceDriverRegistry registry, string deviceType)
	{
		bool found = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		Assert.True(found, deviceType);
		Assert.NotNull(platform);
		return platform;
	}

	private static string ValueOf(PlatformDescriptor platform, string key) => Assert.IsType<StubExtension>(platform.Extensions[key]).Value;

	#region The overlay and the caches

	/// <summary>
	/// Verifies the trap of a cache: the descriptor of a registration is read once and shared by every registry copied from it, so an attachment must not be written into it. A registry copied from the default one
	/// shows the attachment, the default one does not, whichever is read first.
	/// </summary>
	[Fact]
	public void TryGetPlatform_AfterTheDefaultRegistryWasRead_ACopyShowsTheAttachmentAndTheDefaultDoesNot()
	{
		// Arrange
		StubExtension extension = new(FIRST_KEY);
		DeviceDriverRegistry defaults = DeviceDriverRegistry.Default;
		PlatformDescriptor before = Read(defaults, "generic");

		// Act
		DeviceDriverRegistry customized = defaults.ToBuilder().AddExtension("generic", extension).Build();
		PlatformDescriptor merged = Read(customized, "generic");
		PlatformDescriptor after = Read(defaults, "generic");

		// Assert
		Assert.True(merged.TryGetExtension(FIRST_KEY, out StubExtension? found));
		Assert.Same(extension, found);
		Assert.Same(before, after);
		Assert.Empty(after.Extensions);
		Assert.NotSame(before, merged);
	}

	/// <summary>
	/// Verifies the same trap in the other order: a customized registry that read the descriptor first leaves the registry it was copied from without the attachment.
	/// </summary>
	[Fact]
	public void TryGetPlatform_WhenTheCustomizedRegistryIsReadFirst_TheOriginalStaysWithoutTheAttachment()
	{
		// Arrange
		DeviceDriverRegistry original = Builder().Build();
		DeviceDriverRegistry customized = original.ToBuilder().AddExtension("acme_os", new StubExtension(FIRST_KEY)).Build();

		// Act
		PlatformDescriptor merged = Read(customized, "acme_os");
		PlatformDescriptor plain = Read(original, "acme_os");

		// Assert
		Assert.Single(merged.Extensions);
		Assert.Empty(plain.Extensions);
		Assert.Same(_acme, plain);
	}

	/// <summary>
	/// Verifies that a registry with no attachment answers the descriptor of the registration itself, as it always did.
	/// </summary>
	[Fact]
	public void TryGetPlatform_WithoutAttachments_ReturnsTheDescriptorOfTheRegistration()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().Build();

		// Act & Assert
		Assert.Same(_acme, Read(registry, "acme_os"));
		Assert.Same(_acme, Read(registry.ToBuilder().Build(), "acme_os"));
	}

	/// <summary>
	/// Verifies that a platform that no attachment targets is answered with the descriptor of its registration itself, not a copy.
	/// </summary>
	[Fact]
	public void TryGetPlatform_OfAPlatformNoAttachmentTargets_ReturnsTheDescriptorItself()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddExtension("acme_os", new StubExtension(FIRST_KEY)).Build();

		// Act & Assert
		Assert.Same(_other, Read(registry, "other_os"));
		Assert.Same(_other, Read(registry, "OTHER_OS"));
	}

	/// <summary>
	/// Verifies that the merged descriptor is the descriptor of the registration with the attached entry, and nothing else changed.
	/// </summary>
	[Fact]
	public void TryGetPlatform_OfAnAttachedPlatform_ReturnsTheDescriptorWithTheEntry()
	{
		// Arrange
		StubExtension extension = new(FIRST_KEY);
		DeviceDriverRegistry registry = Builder().AddExtension("acme_os", extension).Build();

		// Act
		PlatformDescriptor merged = Read(registry, "acme_os");

		// Assert
		Assert.Equal(_acme with { Extensions = merged.Extensions }, merged);
		Assert.Same(extension, Assert.Single(merged.Extensions).Value);
		Assert.Empty(_acme.Extensions);
		Assert.IsAssignableFrom<FrozenDictionary<string, IPlatformExtension>>(merged.Extensions);
	}

	/// <summary>
	/// Verifies that every key of a platform whose registrations return one descriptor object answers with the same merged descriptor, and that it is made once: a second read, a read through the alias and a read
	/// through the alias return one instance.
	/// </summary>
	[Fact]
	public void TryGetPlatform_ForEveryKeyOfAPlatform_ReturnsOneMergedDescriptor()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddExtension("acme_os", new StubExtension(FIRST_KEY)).Build();

		// Act
		PlatformDescriptor first = Read(registry, "acme_os");

		// Assert
		Assert.Same(first, Read(registry, "acme_os"));
		Assert.Same(first, Read(registry, "ACME_OS"));
		Assert.Same(first, Read(registry, "acme_legacy"));
		Assert.Same(first, Read(registry, "ACME_LEGACY"));
	}

	/// <summary>
	/// Verifies that the merged copy is kept for each descriptor object and not for each platform: two registrations of one platform that create distinct descriptors with the same content each answer a merged
	/// copy of their own, the same one on every read, and both copies hold the attached extension.
	/// </summary>
	[Fact]
	public void TryGetPlatform_ForRegistrationsThatCreateDistinctDescriptorsOfOnePlatform_ReturnsOneMergedCopyForEachDescriptor()
	{
		// Arrange
		StubExtension extension = new(FIRST_KEY);
		PlatformDescriptor first = new() { Name = "acme_os" };
		PlatformDescriptor second = new() { Name = "acme_os" };
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () => new DescriptorDriver(first))
			.Add("acme_os_two", () => new DescriptorDriver(second))
			.AddExtension("acme_os", extension)
			.Build();

		// Act
		PlatformDescriptor ssh = Read(registry, "acme_os");
		PlatformDescriptor telnet = Read(registry, "acme_os_two");

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal(first.Name, second.Name);
		Assert.NotSame(ssh, telnet);
		Assert.Same(ssh, Read(registry, "acme_os"));
		Assert.Same(telnet, Read(registry, "acme_os_two"));
		Assert.Same(extension, ssh.Extensions[FIRST_KEY]);
		Assert.Same(extension, telnet.Extensions[FIRST_KEY]);
	}

	/// <summary>
	/// Verifies that two registries copied from one registry merge on their own: each answers its own merged descriptor.
	/// </summary>
	[Fact]
	public void TryGetPlatform_OnTwoCopies_ReturnsTheirOwnMergedDescriptors()
	{
		// Arrange
		DeviceDriverRegistry original = Builder().Build();
		DeviceDriverRegistry one = original.ToBuilder().AddExtension("acme_os", new StubExtension(FIRST_KEY, "one")).Build();
		DeviceDriverRegistry two = original.ToBuilder().AddExtension("acme_os", new StubExtension(FIRST_KEY, "two")).Build();

		// Act
		PlatformDescriptor fromOne = Read(one, "acme_os");
		PlatformDescriptor fromTwo = Read(two, "acme_os");

		// Assert
		Assert.NotSame(fromOne, fromTwo);
		Assert.Equal("one", ValueOf(fromOne, FIRST_KEY));
		Assert.Equal("two", ValueOf(fromTwo, FIRST_KEY));
	}

	/// <summary>
	/// Verifies that the merge does not create a driver, apart from the one that the registration creates once for its descriptor.
	/// </summary>
	[Fact]
	public void TryGetPlatform_OnAnAttachedRegistry_CreatesTheDriverOnce()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				created++;
				return new DescriptorDriver(_acme);
			})
			.AddExtension("acme_os", new StubExtension(FIRST_KEY))
			.Build();

		// Act
		_ = Read(registry, "acme_os");
		_ = Read(registry, "ACME_OS");

		// Assert
		Assert.Equal(1, created);
	}

	/// <summary>
	/// Verifies that lookups from many threads at once publish one merged descriptor.
	/// </summary>
	[Fact]
	public void TryGetPlatform_FromManyThreadsAtOnce_PublishesOneMergedDescriptor()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddExtension("acme_os", new StubExtension(FIRST_KEY)).Build();
		PlatformDescriptor?[] found = new PlatformDescriptor?[32];

		// Act
		_ = Parallel.For(0, found.Length, index => registry.TryGetPlatform("acme_os", out found[index]));

		// Assert
		Assert.NotNull(found[0]);
		Assert.All(found, platform => Assert.Same(found[0], platform));
	}

	#endregion

	#region Which platform an attachment reaches

	/// <summary>
	/// Verifies that a platform is reached by its name and by an alias its descriptor lists, whatever the letter case and the white space around it.
	/// </summary>
	[Theory]
	[InlineData("acme_os")]
	[InlineData("acme_legacy")]
	[InlineData("ACME_OS")]
	[InlineData("  Acme_Legacy \t")]
	public void AddExtension_ToTheNameOrAnAliasOfThePlatform_ReachesThePlatform(string platform)
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddExtension(platform, new StubExtension(FIRST_KEY)).Build();

		// Act & Assert
		Assert.Contains(FIRST_KEY, Read(registry, "acme_os").Extensions.Keys);
		Assert.Contains(FIRST_KEY, Read(registry, "acme_legacy").Extensions.Keys);
		Assert.Empty(Read(registry, "other_os").Extensions);
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an attachment reaches every key of a built-in platform: the platform is found by the name its descriptor carries, not by the registration.
	/// </summary>
	[Fact]
	public void AddExtension_ToABuiltInPlatformWithAnAlias_ReachesEveryKeyOfThePlatform()
	{
		// Arrange
		DeviceDriverRegistry defaults = AllDrivers.Registry;
		DeviceDriverRegistry registry = defaults.ToBuilder().AddExtension("huawei", new StubExtension(FIRST_KEY)).Build();

		// Act
		string[] reached = [.. registry.DeviceTypes.Where(key => Read(registry, key).Extensions.ContainsKey(FIRST_KEY))];
		string[] huawei = [.. defaults.DeviceTypes.Where(key => string.Equals(Read(defaults, key).Name, "huawei", StringComparison.Ordinal))];

		// Assert
		Assert.Contains("huawei", reached);
		Assert.Contains("huawei_vrp", reached);
		Assert.Equal(huawei, reached);
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that the order of the calls does not matter at the level of the registry builder: an attachment made before the driver is added, or after it, reaches the driver that is registered at the end. The builder
	/// removes nothing that hangs on a driver; the drivers scope does, and a driver that is removed and added again there does not get its attachments back (<see cref="DriverCascadeTests"/>).
	/// </summary>
	[Fact]
	public void AddExtension_BeforeOrAfterTheDriverIsRegistered_ReachesTheDriver()
	{
		// Arrange
		StubExtension extension = new(FIRST_KEY);
		DeviceDriverRegistry before = DeviceDriverRegistry.CreateEmptyBuilder().AddExtension("acme_os", extension).Add("acme_os", static () => new DescriptorDriver(_acme)).Build();
		DeviceDriverRegistry after = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", static () => new DescriptorDriver(_acme)).AddExtension("acme_os", extension).Build();

		// Act & Assert
		Assert.Same(extension, Read(before, "acme_os").Extensions[FIRST_KEY]);
		Assert.Same(extension, Read(after, "acme_os").Extensions[FIRST_KEY]);
		Assert.Empty(before.VerifyExtensions());
		Assert.Empty(after.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that an attachment to a platform does not reach a registration whose descriptor has another name, even when the key of the registration is an alias the attachment names: the descriptor decides.
	/// </summary>
	[Fact]
	public void AddExtension_ToAnAliasTheDescriptorDoesNotList_DoesNotReachThePlatform()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddAlias("acme_extra", "acme_os").AddExtension("acme_extra", new StubExtension(FIRST_KEY)).Build();

		// Act & Assert
		Assert.Empty(Read(registry, "acme_os").Extensions);
		Assert.Empty(Read(registry, "acme_extra").Extensions);
	}

	#endregion

	#region Which entry wins

	/// <summary>
	/// Verifies that an attachment beats the entry the descriptor holds under the same key, and that the other entries of the descriptor are kept.
	/// </summary>
	[Fact]
	public void AddExtension_ForAKeyTheDescriptorHolds_BeatsTheEntryOfTheDescriptor()
	{
		// Arrange
		PlatformDescriptor own = _acme.WithExtension(new StubExtension(FIRST_KEY, "own")).WithExtension(new StubExtension("acme.second", "own"));
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder().Add("acme_os", () => new DescriptorDriver(own)).AddExtension("acme_os", new StubExtension(FIRST_KEY, "attached")).Build();

		// Act
		PlatformDescriptor merged = Read(registry, "acme_os");

		// Assert
		Assert.Equal("attached", ValueOf(merged, FIRST_KEY));
		Assert.Equal("own", ValueOf(merged, "acme.second"));
		Assert.Equal("own", ValueOf(own, FIRST_KEY));
		Assert.Empty(registry.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that the last add wins among adds of one key, and that different keys do not disturb one another.
	/// </summary>
	[Fact]
	public void AddExtension_SeveralTimesForOneKey_TheLastWins()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_legacy", new StubExtension("acme.second", "other"))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "two"))
			.Build();

		// Act
		PlatformDescriptor merged = Read(registry, "acme_os");

		// Assert
		Assert.Equal("two", ValueOf(merged, FIRST_KEY));
		Assert.Equal("other", ValueOf(merged, "acme.second"));
	}

	#endregion

	#region The copies a builder makes

	/// <summary>
	/// Verifies that a builder created from a registry starts with its attachments, that adding to it does not change the registry it came from, and that the registry built from it holds both.
	/// </summary>
	[Fact]
	public void ToBuilder_OnARegistryWithAttachments_CarriesThemOver()
	{
		// Arrange
		DeviceDriverRegistry original = Builder().AddExtension("acme_os", new StubExtension(FIRST_KEY)).Build();

		// Act
		DeviceDriverRegistry copy = original.ToBuilder().AddExtension("acme_os", new StubExtension("acme.second")).Build();
		DeviceDriverRegistry plain = original.ToBuilder().Build();

		// Assert
		Assert.Equal(["acme.first", "acme.second"], Read(copy, "acme_os").Extensions.Keys.Order(StringComparer.Ordinal));
		Assert.Equal(["acme.first"], Read(original, "acme_os").Extensions.Keys);
		Assert.Equal(["acme.first"], Read(plain, "acme_os").Extensions.Keys);
	}

	/// <summary>
	/// Verifies that a builder that goes on after Build does not change the registry it built.
	/// </summary>
	[Fact]
	public void Build_ThenAddExtension_DoesNotChangeTheRegistryThatWasBuilt()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder().AddExtension("acme_os", new StubExtension(FIRST_KEY));
		DeviceDriverRegistry built = builder.Build();

		// Act
		_ = builder.AddExtension("acme_os", new StubExtension("acme.second")).AddExtension("acme_os", new StubExtension(FIRST_KEY, "later"));

		// Assert
		Assert.Equal(["acme.first"], Read(built, "acme_os").Extensions.Keys);
		Assert.Equal(string.Empty, ValueOf(Read(built, "acme_os"), FIRST_KEY));
		Assert.Empty(built.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that the builder returns itself, so the calls chain.
	/// </summary>
	[Fact]
	public void AddExtension_ReturnsTheBuilder()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();

		// Act & Assert
		Assert.Same(builder, builder.AddExtension("acme_os", new StubExtension(FIRST_KEY)));
	}

	#endregion

	#region Arguments

	/// <summary>
	/// Verifies that a platform that is missing is refused: null with a null reference exception, blank with an argument exception.
	/// </summary>
	[Fact]
	public void AddExtension_WithoutAPlatform_Throws()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(FIRST_KEY);

		// Act & Assert
		Assert.Equal("platform", Assert.Throws<ArgumentNullException>(() => builder.AddExtension(null!, extension)).ParamName);
		Assert.Equal("platform", Assert.Throws<ArgumentException>(() => builder.AddExtension(" ", extension)).ParamName);
	}

	/// <summary>
	/// Verifies that a missing extension is refused.
	/// </summary>
	[Fact]
	public void AddExtension_WithoutAnExtension_Throws()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();

		// Act & Assert
		Assert.Equal("extension", Assert.Throws<ArgumentNullException>(() => builder.AddExtension("acme_os", null!)).ParamName);
	}

	/// <summary>
	/// Verifies that a platform that does not follow the grammar of a platform name is refused, and that the message does not quote it.
	/// </summary>
	[Theory]
	[InlineData("Quoted Marker 3f9a")]
	[InlineData("9acme")]
	[InlineData("acme-os")]
	[InlineData("acme/os")]
	[InlineData("_acme")]
	public void AddExtension_ToAPlatformThatIsNotAName_Throws(string platform)
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(FIRST_KEY);

		// Act
		ArgumentException added = Assert.Throws<ArgumentException>(() => builder.AddExtension(platform, extension));

		// Assert
		Assert.Equal("platform", added.ParamName);
		Assert.DoesNotContain("Marker", added.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an extension whose key does not follow the grammar, or that has no key, is refused, and that the message does not quote the key.
	/// </summary>
	[Theory]
	[InlineData("Quoted-Marker-3f9a")]
	[InlineData("")]
	[InlineData(null)]
	public void AddExtension_WithAKeyThatIsNotValid_Throws(string? key)
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(key!);

		// Act
		ArgumentException added = Assert.Throws<ArgumentException>(() => builder.AddExtension("acme_os", extension));

		// Assert
		Assert.Equal("extension", added.ParamName);
		Assert.DoesNotContain("Marker", added.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an extension that does not validate is refused at the call, with every path in the message.
	/// </summary>
	[Fact]
	public void AddExtension_WithAnExtensionThatIsNotValid_ThrowsListingEveryPath()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();
		StubExtension extension = new(FIRST_KEY) { Problems = ["Member[0]", "Other"] };

		// Act
		ArgumentException added = Assert.Throws<ArgumentException>(() => builder.AddExtension("acme_os", extension));

		// Assert
		Assert.Equal("extension", added.ParamName);
		Assert.Contains("Extensions[acme.first].Member[0]: The stub is broken.", added.Message, StringComparison.Ordinal);
		Assert.Contains("Extensions[acme.first].Other: The stub is broken.", added.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a refused call leaves the builder as it was.
	/// </summary>
	[Fact]
	public void AddExtension_WhenItThrows_LeavesTheBuilderUnchanged()
	{
		// Arrange
		DeviceDriverRegistryBuilder builder = Builder();

		// Act
		_ = Assert.Throws<ArgumentException>(() => builder.AddExtension("acme_os", new StubExtension(FIRST_KEY) { Problems = ["Member"] }));

		// Assert
		Assert.Empty(Read(builder.Build(), "acme_os").Extensions);
	}

	#endregion

	#region VerifyExtensions

	/// <summary>
	/// Verifies that a registry with no attachment has nothing to verify and creates no driver to find out.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithoutAttachments_ReportsNothingAndCreatesNoDriver()
	{
		// Arrange
		int created = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				created++;
				return new DescriptorDriver(_acme);
			})
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Empty(problems);
		Assert.Equal(0, created);
		Assert.Empty(DeviceDriverRegistry.Default.VerifyExtensions());
	}

	/// <summary>
	/// Verifies that a registry whose attachments all reach their platforms reports nothing, and that it creates the driver of the targeted platforms only.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithAttachmentsThatReachTheirPlatforms_ReportsNothingAndMaterializesOnlyTheTargets()
	{
		// Arrange
		int acme = 0;
		int other = 0;
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("acme_os", () =>
			{
				acme++;
				return new DescriptorDriver(_acme);
			})
			.AddAlias("acme_legacy", "acme_os")
			.Add("other_os", () =>
			{
				other++;
				return new DescriptorDriver(_other);
			})
			.AddExtension("acme_os", new StubExtension(FIRST_KEY))
			.AddExtension("acme_legacy", new StubExtension("acme.second"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Empty(problems);
		Assert.Equal(1, acme);
		Assert.Equal(0, other);
	}

	/// <summary>
	/// Verifies the message for a platform that no driver of the registry is registered under, that it is not repeated for the same platform and key, and that the target is the normalized one.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForAPlatformNoDriverIsRegisteredUnder_ReportsItOnce()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddExtension("Missing_OS", new StubExtension(FIRST_KEY))
			.AddExtension("missing_os", new StubExtension(FIRST_KEY, "again"))
			.AddExtension("missing_os", new StubExtension("acme.second"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(
			[
				"The extension 'acme.first' is attached to the platform 'missing_os', which no driver of the registry is registered under.",
				"The extension 'acme.second' is attached to the platform 'missing_os', which no driver of the registry is registered under.",
			],
			problems);
	}

	/// <summary>
	/// Verifies the message for a key that is registered but whose descriptor is another platform: the attachment names a key that is an alias of the registry and not of the descriptor.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForAKeyWhoseDescriptorIsAnotherPlatform_ReportsThePlatformToUse()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder().AddAlias("acme_extra", "acme_os").AddExtension("acme_extra", new StubExtension(FIRST_KEY)).Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(
			["The extension 'acme.first' is attached to the platform 'acme_extra', but the driver registered under that key describes the platform 'acme_os'. Attach it to 'acme_os'."],
			problems);
	}

	/// <summary>
	/// Verifies the message for two different values that are added to one key of one platform, that the last still wins, and that it is reported once however many pairs there are.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForDifferentValuesAddedToOneKey_ReportsOneConflictAndTheLastStillWins()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_legacy", new StubExtension(FIRST_KEY, "two"))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "three"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(["Two different values are attached to the extension 'acme.first' of the platform 'acme_os'. Attach one of them, or use UpdatePlatformExtension to choose."], problems);
		Assert.Equal("three", ValueOf(Read(registry, "acme_os"), FIRST_KEY));
	}

	/// <summary>
	/// Verifies that values that are the same instance or equal are not a conflict, and that different values on different keys or on different platforms are not either.
	/// </summary>
	[Fact]
	public void VerifyExtensions_ForEqualValuesOrDifferentKeysOrPlatforms_ReportsNothing()
	{
		// Arrange
		StubExtension same = new(FIRST_KEY, "one");
		DeviceDriverRegistry registry = Builder()
			.AddExtension("acme_os", same)
			.AddExtension("acme_os", same)
			.AddExtension("acme_legacy", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_os", new StubExtension("acme.second", "x"))
			.AddExtension("acme_os", new StubExtension("acme.third", "y"))
			.AddExtension("other_os", new StubExtension(FIRST_KEY, "different"))
			.Build();

		// Act & Assert
		Assert.Empty(registry.VerifyExtensions());
		Assert.Equal("one", ValueOf(Read(registry, "acme_os"), FIRST_KEY));
		Assert.Equal("different", ValueOf(Read(registry, "other_os"), FIRST_KEY));
	}

	/// <summary>
	/// Verifies that a conflict, a missing platform and a mismatch are reported together, each as its own message.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithSeveralProblems_ReportsAllOfThem()
	{
		// Arrange
		DeviceDriverRegistry registry = Builder()
			.AddAlias("acme_extra", "acme_os")
			.AddExtension("missing_os", new StubExtension(FIRST_KEY))
			.AddExtension("acme_extra", new StubExtension(FIRST_KEY))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "one"))
			.AddExtension("acme_os", new StubExtension(FIRST_KEY, "two"))
			.Build();

		// Act
		IReadOnlyList<string> problems = registry.VerifyExtensions();

		// Assert
		Assert.Equal(3, problems.Count);
		Assert.Contains(problems, static problem => problem.Contains("no driver of the registry is registered under", StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.Contains("describes the platform 'acme_os'", StringComparison.Ordinal));
		Assert.Contains(problems, static problem => problem.Contains("Two different values", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a factory that fails fails the verification with the exception it throws, as it fails a lookup of the platform.
	/// </summary>
	[Fact]
	public void VerifyExtensions_WithAFactoryThatFails_ThrowsWhatTheFactoryThrows()
	{
		// Arrange
		DeviceDriverRegistry registry = DeviceDriverRegistry.CreateEmptyBuilder()
			.Add("broken_os", static () => throw new InvalidOperationException("The driver cannot be created."))
			.AddExtension("broken_os", new StubExtension(FIRST_KEY))
			.Build();

		// Act & Assert
		_ = Assert.Throws<InvalidOperationException>(registry.VerifyExtensions);
	}

	#endregion
}
