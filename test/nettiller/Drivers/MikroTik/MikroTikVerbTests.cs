// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.MikroTik;

/// <summary>
/// Tests of the verbs of the MikroTik package on the drivers scope: what a host holds without them, what the add verb puts in the registry and in the feature log, what the remove verb takes out again, and how the verbs treat a second call, a missing
/// driver and a missing argument.
/// </summary>
/// <remarks>
/// <para>
/// The model that the drivers scope keeps is internal to NetTiller.Core, so the tests read the result through public surfaces only: the driver registry that a host builds with <c>AddNetTiller</c>, and the feature catalog of its container.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikVerbTests
{
	private const string DEVICE_TYPE = "mikrotik_routeros";

	private const string ASSEMBLY_NAME = "GoldBull.NetTiller.Drivers.MikroTik";

	private const string HOST_OWNER = "Acme.Host";

	private const string CORE_OWNER = "GoldBull.NetTiller.Core";

	private const string PROBE = "/system resource print without-paging";

	private const string KEY = "lab";

	/// <summary>
	/// Verifies that a host that calls no driver verb holds no MikroTik platform: the platform comes with the package of the driver and with nothing else.
	/// </summary>
	[Fact]
	public void AddNetTiller_WithoutAnyDriverVerb_HoldsNoMikroTikPlatform()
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
	public void AddMikroTikDriver_OnAHost_ResolvesTheDriverOfThisPackage()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddMikroTikDriver());

		// Assert
		Assert.Contains(DEVICE_TYPE, host.DeviceTypes);
		Assert.True(host.HasPlatform);
		Assert.Equal(ASSEMBLY_NAME, host.DriverAssembly);
		Assert.Equal("MikroTikDriver", host.DriverTypeName);
		Assert.Equal(DEVICE_TYPE, host.PlatformName);
	}

	/// <summary>
	/// Verifies that the add verb records one Added entry for the platform on the driver seam under the owner of this package, so the feature log tells which package supplied the driver.
	/// </summary>
	[Fact]
	public void AddMikroTikDriver_OnAHost_RecordsTheAddUnderTheOwnerOfThePackage()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddMikroTikDriver());

		// Assert
		FeatureRecord added = Assert.Single(host.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Added);
		Assert.Equal(ASSEMBLY_NAME, added.Owner);
		Assert.Equal(FeatureSeams.DRIVER, added.Seam);
		Assert.Equal(FeatureScope.Container, added.Scope);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that a second call of the add verb changes nothing and says nothing: the definition it adds is the same object every time, so the registry and the feature log are those of one call.
	/// </summary>
	[Fact]
	public void AddMikroTikDriver_CalledTwice_ChangesNothingTheSecondTimeAndWritesNoFinding()
	{
		// Arrange
		HostView once = Build(static drivers => drivers.AddMikroTikDriver());

		// Act
		HostView twice = Build(static drivers => drivers.AddMikroTikDriver().AddMikroTikDriver());

		// Assert
		Assert.Equal(once.DeviceTypes, twice.DeviceTypes);
		Assert.Equal(once.History, twice.History);
		Assert.Empty(twice.Findings);
	}

	/// <summary>
	/// Verifies that the remove verb takes the driver out again, so a host that adds and then removes it holds the keys of a host that never had it, and the platform and the driver are gone from the registry.
	/// </summary>
	[Fact]
	public void RemoveMikroTikDriver_AfterTheAdd_LeavesTheRegistryAsWithoutBoth()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.DoesNotContain(DEVICE_TYPE, removed.DeviceTypes);
		Assert.False(removed.HasPlatform);
		Assert.Contains(removed.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == ASSEMBLY_NAME);
		Assert.DoesNotContain(removed.Effective, static record => record.Key == DEVICE_TYPE);
	}

	/// <summary>
	/// Verifies that the remove verb on a host that does not hold the driver is information and nothing else: it changes no key and no effective item and writes no problem, one finding for the driver and one for each of the two configuration rules that it
	/// would have taken out.
	/// </summary>
	[Fact]
	public void RemoveMikroTikDriver_WithoutTheDriver_IsInformationAndChangesNothing()
	{
		// Arrange
		HostView plain = Build(null);

		// Act
		HostView removed = Build(static drivers => drivers.RemoveMikroTikDriver());

		// Assert
		Assert.Equal(plain.DeviceTypes, removed.DeviceTypes);
		Assert.Equal(plain.Effective, removed.Effective);
		Assert.Equal(3, removed.Findings.Count);
		Assert.All(removed.Findings, static finding => Assert.Equal(FeatureSeverity.Information, finding.Severity));
		FeatureFinding driver = Assert.Single(removed.Findings, static finding => finding.Seam == FeatureSeams.DRIVER);
		Assert.Equal(DEVICE_TYPE, driver.Key);
		Assert.Equal(ASSEMBLY_NAME, driver.Owner);
		Assert.Equal(2, removed.Findings.Count(static finding => finding.Seam == FeatureSeams.CONFIG_RULE && finding.Owner == CORE_OWNER));
	}

	/// <summary>
	/// Verifies that the detection signature goes with the driver: no platform of a host without the driver carries the probe of RouterOS, the platform of a host that added it is the only one that does, and a host that removed it again has none.
	/// </summary>
	[Fact]
	public void AddMikroTikDriver_ThenRemove_PutsTheProbeInThePlatformAndTakesItOutAgain()
	{
		// Act
		HostView plain = Build(null);
		HostView added = Build(static drivers => drivers.AddMikroTikDriver());
		HostView removed = Build(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver());

		// Assert
		Assert.Empty(plain.DetectionHolders);
		Assert.Equal([DEVICE_TYPE], added.DetectionHolders);
		Assert.Empty(removed.DetectionHolders);
	}

	/// <summary>
	/// Verifies that a call of the add verb from the builder of a credential domain writes one piece of information that the drivers apply to every domain, once, and nothing else: the two configuration rules are put in force for the whole container through the
	/// scope of the default domain, so they add no finding of their own. The default builder writes none (see the test of the add record).
	/// </summary>
	[Fact]
	public void AddMikroTikDriver_OnAKeyedBuilder_RecordsOneInformationThatItAppliesToEveryDomain()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddMikroTikDriver(), KEY);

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
	public void AddAndRemoveMikroTikDriver_OnAKeyedBuilder_RecordOneInformationEachAboutTheDriverOnly()
	{
		// Act
		HostView keyed = Build(static drivers => drivers.AddMikroTikDriver().RemoveMikroTikDriver(), KEY);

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
		HostView oldGroupRemoved = Build(static drivers => drivers.AddMikroTikDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "MikroTik"));
		HostView newGroupRemoved = Build(static drivers => drivers.AddMikroTikDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).RemoveGroup(HOST_OWNER, "Edge"));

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
	public void AddMikroTikDriver_AfterAnotherOwnerUpdatedTheDriver_FindsTheDriverItsOwn()
	{
		// Act
		HostView host = Build(static drivers => drivers.AddMikroTikDriver().Update(HOST_OWNER, DEVICE_TYPE, static definition => definition with { Group = "Edge" }).AddMikroTikDriver());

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
		HostView host = Build(static drivers => drivers.AddMikroTikDriver().Remove(HOST_OWNER, DEVICE_TYPE));

		// Assert
		Assert.DoesNotContain(DEVICE_TYPE, host.DeviceTypes);
		Assert.Contains(host.History, static record => record.Key == DEVICE_TYPE && record.Action == FeatureAction.Removed && record.Owner == HOST_OWNER);
		Assert.Empty(host.Findings);
	}

	/// <summary>
	/// Verifies that the add verb checks its argument first and names it, and that the remove verb does the same.
	/// </summary>
	[Fact]
	public void TheVerbs_OnANullBuilder_ThrowAndNameTheBuilder()
	{
		// Act
		ArgumentNullException add = Assert.Throws<ArgumentNullException>(static () => MikroTikDriverExtensions.AddMikroTikDriver(null!));
		ArgumentNullException remove = Assert.Throws<ArgumentNullException>(static () => MikroTikDriverExtensions.RemoveMikroTikDriver(null!));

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
		Assert.Equal(ASSEMBLY_NAME, typeof(MikroTikDriverExtensions).Assembly.GetName().Name);
		Assert.Equal(ASSEMBLY_NAME, MikroTikDriverExtensions.OWNER);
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
		string[] detectionHolders = [.. registry.DeviceTypes.Where(type => registry.TryGetPlatform(type, out PlatformDescriptor? described) && described.Detection.Any(static signature => string.Equals(signature.Command, PROBE, StringComparison.Ordinal))).Order(StringComparer.Ordinal)];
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
