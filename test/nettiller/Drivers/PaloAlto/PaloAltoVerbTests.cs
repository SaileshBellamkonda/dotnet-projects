// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.PaloAlto;

/// <summary>
/// Tests of the verbs of the PaloAlto package on the drivers scope: what a host holds without them, what the add verb puts in the registry and in the feature log, what the remove verb takes out again, and how the verbs treat a second call, a missing
/// driver and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PaloAltoVerbTests
{
	private const string DEVICE_TYPE = "paloalto_panos";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.PaloAlto";

	private const string GROUP_NAME = "PaloAlto";

	private const string HOST_OWNER = "Acme.Host";

	private const string FINGERPRINT_PATTERN = @"model:[ \t]+PA";

	private const string KEY = "lab";

	// The fixed text of the problem that a second owner on one driver key gets, written out here so that a change of the wording is a deliberate change of this test.
	private const string ADDED_TEXT = "The item was added before by another package, so this call changed nothing. Add it from one package only.";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no PAN-OS platform: the platform comes with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoPaloAltoPlatform()
	{
		// Act
		HostView plain = Build(null);

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, plain.DeviceTypes);
		Assert.False(plain.HasPlatform);
		Assert.Contains("generic", plain.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb puts the driver of this package in the registry under the key of the platform: the type of the driver is defined in the assembly of this package, and the platform is the one the driver describes.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_OnAHost_ResolvesTheDriverOfThisPackage()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddPaloAltoDriver());

		// Assert
		Assert.Contains(DEVICE_TYPE, host.DeviceTypes);
		Assert.True(host.HasPlatform);
		Assert.Equal(ASSEMBLY_NAME, host.DriverAssembly);
		Assert.Equal("PaloAltoPanosDriver", host.DriverTypeName);
		Assert.Equal(DEVICE_TYPE, host.PlatformName);
	}

	/// <summary>
	/// Verifies that the driver serves one key and no alias: the registry of a host that added the driver holds exactly one key more than the registry of a host that did not.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_OnAHost_AddsExactlyOneKey()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView host = Build(static drivers => drivers.AddPaloAltoDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes.Count + 1, host.DeviceTypes.Count);
		Assert.Equal([.. plain.DeviceTypes.Append(DEVICE_TYPE).Order(StringComparer.Ordinal)], host.DeviceTypes);
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry for the platform on the driver seam under the owner of this package, so the feature log tells which package supplied the driver.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_OnAHost_RecordsTheAddUnderTheOwnerOfThePackage()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddPaloAltoDriver());

		// Assert
		FeatureRecord added = Assert.Single(host.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Added);
		Assert.Equal(ASSEMBLY_NAME, added.Owner);
		Assert.Equal(FeatureSeams.DRIVER, added.Seam);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time, so the registry and the feature log are those of one call, with one Added entry for the platform.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddPaloAltoDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddPaloAltoDriver().AddPaloAltoDriver());

		// Assert
		Assert.Contains(DEVICE_TYPE, twice.DeviceTypes);
		_ = Assert.Single(twice.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Added);
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb takes the driver out again, so a host that adds and then removes it holds the keys of a host that never had it, and the platform and the driver are gone from the registry.
	/// </summary>
	[Fact]
	public void RemovePaloAltoDriver_AfterTheAdd_LeavesTheRegistryAsWithoutBoth()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.DoesNotContain(DEVICE_TYPE, removed.DeviceTypes);
		Assert.False(removed.HasPlatform);
		Assert.Contains(removed.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.DoesNotContain(removed.Effective, static record => record.Key == DEVICE_TYPE);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: it changes no key and no effective item and writes no problem, one finding for the driver. The driver has no configuration rule to take out.
	/// </summary>
	[Fact]
	public void RemovePaloAltoDriver_WithoutTheDriver_IsInformationAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemovePaloAltoDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		FeatureFinding driver = Assert.Single(removed.Findings);
		Assert.Equal(FeatureSeverity.Information, driver.Severity);
		Assert.Equal(FeatureSeams.DRIVER, driver.Seam);
		Assert.Equal(DEVICE_TYPE, driver.Key);
		Assert.Equal(ASSEMBLY_NAME, driver.Owner);
	}

	/// <summary>
	/// Verifies that the detection signature goes with the driver: no platform of a host without the driver carries the model-row fingerprint of PAN-OS, the platform of a host that added it is the only one that does, and a host that removed it again has none.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_ThenRemove_PutsTheFingerprintInThePlatformAndTakesItOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView added = Build(static drivers => drivers.AddPaloAltoDriver());
		HostView removed = Build(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.Equal([DEVICE_TYPE], added.DetectionHolders);
		Assert.Empty(removed.DetectionHolders);
	}

	/// <summary>
	/// Verifies that the port-state profile goes with the driver: the registry of a host that added the driver holds the profile of the platform, and the registry of a host without it, or after the removal, holds none.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_ThenRemove_PutsTheProfileInThePlatformAndTakesItOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView added = Build(static drivers => drivers.AddPaloAltoDriver());
		HostView removed = Build(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver());

		// Assert
		Assert.False(plain.HasPortStateProfile);
		Assert.True(added.HasPortStateProfile);
		Assert.False(removed.HasPortStateProfile);
	}

	/// <summary>
	/// Verifies that a call of the add verb from the builder of a credential domain writes one piece of information that the drivers apply to every domain, once, and nothing else. The default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddPaloAltoDriver(), KEY);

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
	/// Verifies the same for the pair of verbs: the add and the remove from the builder of a credential domain write one piece of information each, both about the driver.
	/// </summary>
	[Fact]
	public void AddAndRemovePaloAltoDriver_OnAKeyedBuilder_RecordOneInformationEach()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddPaloAltoDriver().RemovePaloAltoDriver(), KEY);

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
	/// Verifies that a host of another owner changes the driver of this package in place with the update verb of the drivers scope: the update moves the driver to another group (the group verb of the drivers scope finds it there and no longer in the old group),
	/// the description keeps what was attached to it (the port-state profile), and the call is recorded as an update under the owner of the host. This is the shape of a host that adds the default drivers and then customizes one of them.
	/// </summary>
	[Fact]
	public void Update_ByAnotherOwner_ChangesTheGroupOfTheDriverAndKeepsWhatIsAttached()
	{
		// Act
		HostView oldGroupRemoved = Build(static drivers => drivers.AddPaloAltoDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView newGroupRemoved = Build(static drivers => drivers.AddPaloAltoDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.Contains(DEVICE_TYPE, oldGroupRemoved.DeviceTypes);
		Assert.True(oldGroupRemoved.HasPortStateProfile);
		Assert.Equal(ASSEMBLY_NAME, oldGroupRemoved.DriverAssembly);
		Assert.Contains(oldGroupRemoved.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Updated && record.Owner == HOST_OWNER);
		Assert.DoesNotContain(oldGroupRemoved.Findings, static finding => finding.Severity == FeatureSeverity.Problem);
		Assert.DoesNotContain(DEVICE_TYPE, newGroupRemoved.DeviceTypes);
		Assert.Contains(newGroupRemoved.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
	}

	/// <summary>
	/// Verifies that the driver keeps the owner that added it when another owner updates it: the verb of this package, called again, finds the driver its own and writes information that the driver was added before, never a problem about a driver of another owner.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddPaloAltoDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).AddPaloAltoDriver());

		// Assert
		FeatureFinding finding = Assert.Single(host.Findings);
		Assert.Equal(FeatureSeverity.Information, finding.Severity);
		Assert.Equal(ASSEMBLY_NAME, finding.Owner);
		Assert.Equal(DEVICE_TYPE, finding.Key);
		Assert.DoesNotContain(host.Findings, static found => found.Severity == FeatureSeverity.Problem);
		Assert.Equal(ASSEMBLY_NAME, host.DriverAssembly);
	}

	/// <summary>
	/// Verifies that the owner of a removal is the actor and never a filter: a host of another owner removes the driver of this package, and the registry no longer holds it.
	/// </summary>
	[Fact]
	public void Remove_ByAnotherOwner_RemovesTheDriverOfThisPackage()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddPaloAltoDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, host.DeviceTypes);
		Assert.Contains(host.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the group verb of the drivers scope finds the driver of this package in its own group, <c>PaloAlto</c>, whatever the owner that calls it, and that the name of another group leaves the driver where it is.
	/// </summary>
	[Fact]
	public void RemoveGroup_ByAnotherOwner_RemovesTheDriverOfThisPackageByTheNameOfItsGroup()
	{
		// Act
		HostView removed = Build(static drivers => drivers.AddPaloAltoDriver().RemoveGroup(HOST_OWNER, GROUP_NAME));
		HostView untouched = Build(static drivers => drivers.AddPaloAltoDriver().RemoveGroup(HOST_OWNER, "Edge"));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, removed.DeviceTypes);
		Assert.Contains(removed.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Contains(DEVICE_TYPE, untouched.DeviceTypes);
		Assert.DoesNotContain(untouched.History, static record => record.Action == FeatureAction.Removed);
	}

	/// <summary>
	/// Verifies that the add verb on a host where another owner already holds the key of the platform is a start-up problem and adds nothing: the one finding, unfiltered, is the problem with the fixed text under the owner of this package, it is the one open problem,
	/// the effective driver of the key stays the one of the other owner, the log holds no add by this package, and the options of the container refuse to start with the text of the problem.
	/// </summary>
	[Fact]
	public void AddPaloAltoDriver_WhenAnotherOwnerHoldsTheKey_IsAStartupProblemAndAddsNothing()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureDrivers(static drivers => drivers.Add(HOST_OWNER, new DriverDefinition("Edge", PanOsPlatform.Descriptor, static _ => new PaloAltoPanosDriver())).AddPaloAltoDriver());
		using ServiceProvider provider = services.BuildServiceProvider();
		FeatureCatalog catalog = provider.GetRequiredService<FeatureCatalog>();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<NetTillerOptions>>().Value);

		// Assert
		FeatureFinding problem = new(FeatureSeams.DRIVER, DEVICE_TYPE, null, FeatureSeverity.Problem, ADDED_TEXT, ASSEMBLY_NAME);
		Assert.Equal([problem], catalog.Findings);
		Assert.Equal([problem], catalog.OpenProblems);
		Assert.Equal(HOST_OWNER, Assert.Single(catalog.Effective, static record => record.Key == DEVICE_TYPE).Owner);
		Assert.DoesNotContain(catalog.History, static record => record.Key == DEVICE_TYPE && record.Owner == ASSEMBLY_NAME);
		Assert.Equal([$"NetTiller feature problem on the seam 'driver' (key '{DEVICE_TYPE}'): {ADDED_TEXT}"], failure.Failures);
	}

	/// <summary>
	/// Verifies that the add verb checks its argument first and names it, and that the remove verb does the same.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => PaloAltoDriverExtensions.AddPaloAltoDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => PaloAltoDriverExtensions.RemovePaloAltoDriver(null!));

		// Assert
		Assert.Equal("drivers", add.ParamName);
		Assert.Equal("drivers", remove.ParamName);
	}

	/// <summary>
	/// Verifies that the owner constant of the verbs is the full name of the assembly that defines them, as the owner of every package is.
	/// </summary>
	[Fact]
	public void Owner_OfTheVerbs_IsTheNameOfTheAssembly()
	{
		// Assert
		Assert.Equal(ASSEMBLY_NAME, typeof(PaloAltoDriverExtensions).Assembly.GetName().Name);
		Assert.Equal(ASSEMBLY_NAME, PaloAltoDriverExtensions.OWNER);
	}

	/// <summary>
	/// Verifies that the group constant of the verbs is <c>PaloAlto</c>, the name that the group verb of the drivers scope finds the driver by.
	/// </summary>
	[Fact]
	public void Group_OfTheDriver_IsPaloAlto()
	{
		// Assert
		Assert.Equal("PaloAlto", PaloAltoDriverExtensions.GROUP);
	}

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
		DeviceDriver? driver = hasPlatform ? registry.Resolve(DEVICE_TYPE) : null;
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Pattern, FINGERPRINT_PATTERN, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
		return new HostView(
			[.. registry.DeviceTypes.Order(StringComparer.Ordinal)],
			hasPlatform,
			platform?.Name,
			platform?.Extensions.ContainsKey("port-state") ?? false,
			driver?.GetType().Assembly.GetName().Name,
			driver?.GetType().Name,
			[.. catalog.History],
			[.. catalog.Effective],
			[.. catalog.Findings],
			detectionHolders);
	}

	private sealed record HostView(
		IReadOnlyList<string> DeviceTypes,
		bool HasPlatform,
		string? PlatformName,
		bool HasPortStateProfile,
		string? DriverAssembly,
		string? DriverTypeName,
		IReadOnlyList<FeatureRecord> History,
		IReadOnlyList<FeatureRecord> Effective,
		IReadOnlyList<FeatureFinding> Findings,
		IReadOnlyList<string> DetectionHolders);
}
