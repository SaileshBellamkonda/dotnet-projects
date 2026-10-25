// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the verbs of the Arista package on the drivers scope: what a host holds without them, what the add verb puts in the registry (the platform key, which has no alias) and in the feature log, what the remove verb takes out again, how the three
/// configuration rules of the platform come and go with the verbs, and how the verbs treat a second call, a missing driver, a key that another owner holds and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container. Every expected key, owner,
/// group and text is a literal written out here, so a change of one of them is a deliberate change of a test.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaVerbTests
{
	private const string DEVICE_TYPE = "arista_eos";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.Arista";

	private const string GROUP_NAME = "Arista";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string FINGERPRINT_COMMAND = "show version";

	private const string KEY = "lab";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no Arista platform: the platform comes with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoAristaPlatform()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, plain.DeviceTypes);
		Assert.False(plain.Primary.HasPlatform);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb puts the driver of this package in the registry under the key of the platform: the type of the driver is defined in the assembly of this package, and the platform is the one the driver describes.
	/// </summary>
	[Fact]
	public void AddAristaDriver_OnAHost_ResolvesTheDriverOfThisPackageUnderTheKeyOfThePlatform()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver());

		// Assert
		Assert.Contains(DEVICE_TYPE, host.DeviceTypes);
		Assert.Equal(new KeyView(true, "arista_eos", ASSEMBLY_NAME, "AristaDriver"), host.Primary);
	}

	/// <summary>
	/// Verifies that the driver serves exactly one key and has no alias: the registry of a host that added the driver holds the keys of a host that did not and the platform key, and no other, and the description of the platform lists no alias.
	/// </summary>
	[Fact]
	public void AddAristaDriver_OnAHost_AddsExactlyTheOneKeyAndNoAlias()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 1, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Append("arista_eos").Order(StringComparer.Ordinal)], host.DeviceTypes);
		Assert.Empty(host.Aliases);
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry for the platform on the driver seam under the owner of this package, so the feature log tells which package supplied the driver, and writes no finding.
	/// </summary>
	[Fact]
	public void AddAristaDriver_OnAHost_RecordsTheAddUnderTheOwnerOfThePackage()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver());

		// Assert
		FeatureRecord added = Assert.Single(host.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE && record.Action == FeatureAction.Added);
		Assert.Equal(ASSEMBLY_NAME, added.Owner);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb puts the three configuration rules of the platform in force: the feature log of a host that added the driver holds three Added entries on the configuration-rule seam under the family-rule keys that the host without the driver does not hold,
	/// all three are effective items, and the add writes no finding.
	/// </summary>
	[Fact]
	public void AddAristaDriver_OnAHost_PutsTheThreeFamilyRulesInForce()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver());

		// Assert
		Assert.DoesNotContain(plain.History, IsFamilyRule);
		FeatureRecord[] added = [.. host.History.Where(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added)];
		Assert.Equal(3, added.Length);
		Assert.Equal(3, added.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(3, host.Effective.Count(IsFamilyRule));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time and the rules are put in force once, so the registry and the feature log are those of one call, with one Added entry for the platform
	/// and one for each of the three rules.
	/// </summary>
	[Fact]
	public void AddAristaDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddAristaDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddAristaDriver().AddAristaDriver());

		// Assert
		Assert.Contains(DEVICE_TYPE, twice.DeviceTypes);
		_ = Assert.Single(twice.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE && record.Action == FeatureAction.Added);
		Assert.Equal(3, twice.History.Count(static record => IsFamilyRule(record) && record.Action == FeatureAction.Added));
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the registry makes a new driver for every session: two resolutions of the key give two objects of the driver of this package, and one object is never shared.
	/// </summary>
	[Fact]
	public void AddAristaDriver_OnAHost_MakesANewDriverForEveryResolution()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.AddAristaDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();

		// Act
		DeviceDriver first = registry.Resolve(DEVICE_TYPE);
		DeviceDriver second = registry.Resolve(DEVICE_TYPE);

		// Assert
		Assert.NotSame(first, second);
		Assert.Equal("AristaDriver", first.GetType().Name);
		Assert.Equal("AristaDriver", second.GetType().Name);
		Assert.Equal(first.GetType(), second.GetType());
	}

	/// <summary>
	/// Verifies that the remove verb takes the driver out again, so a host that adds and then removes it holds the keys of a host that never had it, and the platform and the driver are gone from the registry.
	/// </summary>
	[Fact]
	public void RemoveAristaDriver_AfterTheAdd_LeavesTheRegistryAsWithoutIt()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddAristaDriver().RemoveAristaDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.DoesNotContain(DEVICE_TYPE, removed.DeviceTypes);
		Assert.False(removed.Primary.HasPlatform);
		Assert.Contains(removed.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.DoesNotContain(removed.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE);
	}

	/// <summary>
	/// Verifies that the remove verb withdraws the three configuration rules with the driver: each of the three family rules was recorded as added and as removed, none is an effective item, and the removal writes no finding.
	/// </summary>
	[Fact]
	public void RemoveAristaDriver_AfterTheAdd_WithdrawsTheThreeFamilyRules()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddAristaDriver().RemoveAristaDriver());
		FeatureRecord[] rules = [.. removed.History.Where(IsFamilyRule)];

		// Assert
		Assert.Equal(3, rules.Count(static record => record.Action == FeatureAction.Added));
		Assert.Equal(3, rules.Count(static record => record.Action == FeatureAction.Removed));
		Assert.Equal(3, rules.Select(static record => record.Key).Distinct(StringComparer.Ordinal).Count());
		Assert.DoesNotContain(removed.Effective, IsFamilyRule);
		Assert.Empty(removed.Findings);
	}

	/// <summary>
	/// Verifies that the add verb puts the three rules back after the remove verb took them out: the add verb puts them in force on every call, so the feature log holds six entries for the rules (three added, three removed) and then three more added, and the three rules are
	/// effective items again, with no finding.
	/// </summary>
	[Fact]
	public void AddAristaDriver_AfterRemoveAristaDriver_PutsTheThreeFamilyRulesAndTheDriverBack()
	{
		// Act
		HostView again = Build(static drivers => drivers.AddAristaDriver().RemoveAristaDriver().AddAristaDriver());
		FeatureRecord[] rules = [.. again.History.Where(IsFamilyRule)];

		// Assert
		Assert.Equal(6, rules.Count(static record => record.Action == FeatureAction.Added));
		Assert.Equal(3, rules.Count(static record => record.Action == FeatureAction.Removed));
		Assert.Equal(3, again.Effective.Count(IsFamilyRule));
		Assert.Contains(DEVICE_TYPE, again.DeviceTypes);
		Assert.Equal(new KeyView(true, "arista_eos", ASSEMBLY_NAME, "AristaDriver"), again.Primary);
		Assert.Empty(again.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: it changes no key and no effective item and writes no problem, one finding for the driver and one for each of the three configuration rules that it would have
	/// taken out.
	/// </summary>
	[Fact]
	public void RemoveAristaDriver_WithoutTheDriver_IsInformationAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveAristaDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Equal(4, removed.Findings.Count);
		Assert.All(removed.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		FeatureFinding driver = Assert.Single(removed.Findings, static finding => finding.Seam == FeatureSeams.DRIVER);
		Assert.Equal(DEVICE_TYPE, driver.Key);
		Assert.Equal(ASSEMBLY_NAME, driver.Owner);
		Assert.Equal(3, removed.Findings.Count(static finding => finding.Seam == FeatureSeams.CONFIG_RULE && finding.Owner == CORE_OWNER));
	}

	/// <summary>
	/// Verifies that the remove verb on a host that holds the rules but no longer the driver (another owner removed the driver with the verb of the core) takes the three rules out and says that the driver was not there: one finding, for the driver, and the three rules are no
	/// effective items any more.
	/// </summary>
	[Fact]
	public void RemoveAristaDriver_AfterTheCoreRemovedTheDriver_WithdrawsTheRulesAndSaysTheDriverWasNotThere()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE).RemoveAristaDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(DEVICE_TYPE, finding.Key);
		Assert.DoesNotContain(host.Effective, IsFamilyRule);
		Assert.DoesNotContain(DEVICE_TYPE, host.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the detection signature goes with the driver: no platform of a host without the driver carries the fingerprint of EOS, the platform of a host that added it is the only one that does, and a host that removed it again has none.
	/// </summary>
	[Fact]
	public void AddAristaDriver_ThenRemove_PutsTheFingerprintInThePlatformAndTakesItOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView added = Build(static drivers => drivers.AddAristaDriver());
		HostView removed = Build(static drivers => drivers.AddAristaDriver().RemoveAristaDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.Equal([DEVICE_TYPE], added.DetectionHolders);
		Assert.Empty(removed.DetectionHolders);
	}

	/// <summary>
	/// Verifies that the port-state profile goes with the driver: the registry of a host that added the driver holds the profile of the platform, and the registry of a host without it, or after the removal, holds none.
	/// </summary>
	[Fact]
	public void AddAristaDriver_ThenRemove_PutsTheProfileInThePlatformAndTakesItOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView added = Build(static drivers => drivers.AddAristaDriver());
		HostView removed = Build(static drivers => drivers.AddAristaDriver().RemoveAristaDriver());

		// Assert
		Assert.False(plain.HasPortStateProfile);
		Assert.True(added.HasPortStateProfile);
		Assert.False(removed.HasPortStateProfile);
	}

	/// <summary>
	/// Verifies that a call of the add verb from the builder of a credential domain writes one piece of information that the drivers apply to every domain, once, and nothing else: the three configuration rules are put in force for the whole container through the scope of the
	/// default domain, so they add no finding of their own. The default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddAristaDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddAristaDriver(), KEY);

		// Assert
		FeatureFinding finding = Assert.Single(keyed.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
		Assert.Equal(DEVICE_TYPE, finding.Key);
		Assert.Equal(KEY, finding.Domain);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Contains("every credential domain", finding.Text, StringComparison.Ordinal);
		Assert.Contains(DEVICE_TYPE, keyed.DeviceTypes);
	}

	/// <summary>
	/// Verifies the same for the pair of verbs: the add and the remove from the builder of a credential domain write one piece of information each, both about the driver, and the rules that the verbs put in force and take out write none.
	/// </summary>
	[Fact]
	public void AddAndRemoveAristaDriver_OnAKeyedBuilder_RecordOneInformationEachAboutTheDriverOnly()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddAristaDriver().RemoveAristaDriver(), KEY);

		// Assert
		Assert.Equal(2, keyed.Findings.Count);
		Assert.All(keyed.Findings, static finding =>
		{
			Assert.Equal(FeatureSeverity.Information, finding.Severity);
			Assert.Equal(FeatureSeams.DRIVER, finding.Seam);
			Assert.Equal(DEVICE_TYPE, finding.Key);
		});
		Assert.DoesNotContain(keyed.DeviceTypes, static type => type == DEVICE_TYPE);
	}

	/// <summary>
	/// Verifies that a host of another owner changes the driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group), the
	/// description keeps what was attached to it (the port-state profile), and the call is recorded as an update under the owner of the host. This is the shape of a host that adds the default drivers and then customizes one of them.
	/// </summary>
	[Fact]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached()
	{
		// Act
		HostView oldGroupRemoved = Build(static drivers => drivers.AddAristaDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(static drivers => drivers.AddAristaDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Contains(DEVICE_TYPE, oldGroupRemoved.DeviceTypes);
		Assert.True(oldGroupRemoved.HasPortStateProfile);
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.Primary.DriverAssembly);
		Assert.Contains(oldGroupRemoved.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.DoesNotContain(DEVICE_TYPE, newGroupRemoved.DeviceTypes);
		Assert.Contains(newGroupRemoved.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	[Fact]
	public void AddAristaDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).AddAristaDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(DEVICE_TYPE, finding.Key);
		Assert.DoesNotContain(host.Findings, static found => found.Severity == FeatureSeverity.Problem);
		Assert.Equal(ASSEMBLY_NAME, host.Primary.DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver of this package by the key of the platform, the registry no longer holds it, and the three rules stay in force, because the verb of the core knows nothing of
	/// them (a documented limit: <see cref="AristaDriverExtensions.RemoveAristaDriver"/> withdraws them).
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriverOfThisPackageAndLeavesTheRules()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddAristaDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, host.DeviceTypes);
		Assert.Contains(host.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(3, host.Effective.Count(IsFamilyRule));
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope finds the driver of this package in its own group, <c>Arista</c>, whatever the owner that calls it, that the name of another group leaves the driver where it is, and that the three rules stay in force either way.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheDriverOfThisPackageByTheNameOfItsGroupAndLeavesTheRules()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView untouched = Build(static drivers => drivers.AddAristaDriver().RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, removed.DeviceTypes);
		Assert.Contains(removed.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Equal(3, removed.Effective.Count(IsFamilyRule));
		Assert.Contains(DEVICE_TYPE, untouched.DeviceTypes);
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
		Assert.Equal(3, untouched.Effective.Count(IsFamilyRule));
	}

	/// <summary>
	/// Verifies that the add verb on a host where another owner already holds the key of the platform is a start-up problem and adds nothing: the one finding, unfiltered, is the problem with the fixed text under the owner of this package, it is the one open problem, the
	/// effective driver of the key stays the one of the other owner, the log holds no add of the driver by this package, and the options of the container refuse to start with the text of the problem.
	/// </summary>
	[Fact]
	public void AddAristaDriver_WhenAnotherOwnerHoldsTheKey_IsAStartupProblemAndAddsNoDriver()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", AristaPlatform.Descriptor, static _ => new AristaDriver())).AddAristaDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, DEVICE_TYPE, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE).Owner);
		Assert.DoesNotContain(catalog.History, static record => record.Seam == FeatureSeams.DRIVER && record.Key == DEVICE_TYPE && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{DEVICE_TYPE}'): {ADDED_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that the verbs check their argument first and name it: the add verb and the remove verb both name the builder, and the two helpers that put the rules in force and take them out name the builder of the rules.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => AristaDriverExtensions.AddAristaDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => AristaDriverExtensions.RemoveAristaDriver(null!));
		ArgumentNullException addRules = Assert.Throws<ArgumentNullException>(static () => AristaConfigData.AddRules(null!));
		ArgumentNullException removeRules = Assert.Throws<ArgumentNullException>(static () => AristaConfigData.RemoveRules(null!));

		// Assert
		Assert.Equal("drivers", add.ParamName);
		Assert.Equal("drivers", remove.ParamName);
		Assert.Equal("rules", addRules.ParamName);
		Assert.Equal("rules", removeRules.ParamName);
	}

	/// <summary>
	/// Verifies that the owner constant of the verbs is the full name of the assembly that defines them, as the owner of every package is, and that the templates of the package are added under the same owner.
	/// </summary>
	[Fact]
	public void Owner_OfTheVerbs_IsTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal(ASSEMBLY_NAME, typeof(AristaDriverExtensions).Assembly.GetName().Name);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", AristaDriverExtensions.OWNER);
		Assert.Equal("GoldBull.NetTiller.Drivers.Arista", AristaTemplateExtensions.OWNER);
	}

	/// <summary>
	/// Verifies that the group constant of the verbs is <c>Arista</c>, the name that the group verb of the drivers scope finds the driver by.
	/// </summary>
	[Fact]
	public void Group_OfTheDriver_IsArista()
	{
		// Assert
		Assert.Equal("Arista", AristaDriverExtensions.GROUP);
	}

	private static bool IsFamilyRule(FeatureRecord record) =>
		record.Seam == FeatureSeams.CONFIG_RULE && record.Key.StartsWith("family-volatile-line.", StringComparison.Ordinal);

	private static HostView Build(Action<IDriversBuilder>? configure, string? serviceKey = null)
	{
		ServiceCollection services = new();
		INetTillerBuilder builder = services.AddNetTiller(configure: null, serviceKey: serviceKey);
		if (configure is not null)
		{
			_ = builder.ConfigureDrivers(configure);
		}

		using ServiceProvider provider = services.BuildServiceProvider();
		DeviceDriverRegistry registry = provider.GetRequiredService<DeviceDriverRegistry>();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();
		bool hasPlatform = registry.TryGetPlatform(DEVICE_TYPE, out PlatformDescriptor? platform);
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Command, FINGERPRINT_COMMAND, StringComparison.Ordinal) && string.Equals(signature.Pattern, @"\b(?:Arista|vEOS)\b", StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			KeyOf(registry, DEVICE_TYPE),
			[.. platform?.Aliases ?? []],
			platform?.Extensions.ContainsKey("port-state") ?? false,
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private static KeyView KeyOf(DeviceDriverRegistry registry, string deviceType)
	{
		bool has = registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform);
		DeviceDriver? driver = has ? registry.Resolve(deviceType) : null;
		return new KeyView(has, platform?.Name, driver?.GetType().Assembly.GetName().Name, driver?.GetType().Name);
	}

	private sealed record KeyView(bool HasPlatform, string? PlatformName, string? DriverAssembly, string? DriverTypeName);

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		KeyView Primary,
		IReadOnlyList<string> Aliases,
		bool HasPortStateProfile,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders);
}
