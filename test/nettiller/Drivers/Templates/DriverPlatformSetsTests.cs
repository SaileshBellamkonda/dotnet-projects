// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Templates;

/// <summary>
/// Tests that the platforms of the drivers are grouped by the assembly that defines each driver, with a driver that this test assembly defines, so that the grouping of the real registry is exercised with a second assembly and not only
/// with the injected names of the synthetic cases.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DriverPlatformSetsTests
{
	private const string LOCAL_PLATFORM = "synthetic_os";

	private static readonly string _thisAssembly = typeof(DriverPlatformSetsTests).Assembly.GetName().Name!;

	/// <summary>Verifies that a driver defined in this assembly is grouped under this assembly: it belongs to a vendor folder of this assembly, it is not expected in the shared platform file while this assembly has a folder, and it is expected there while it has none.</summary>
	[Fact]
	public void Build_GroupsADriverUnderTheAssemblyThatDefinesIt()
	{
		// Arrange
		DriverPlatformSets sets = DriverPlatformSets.Build(AddLocalDriver);
		VendorTemplates shared = SyntheticVendors.Memory("shared", [], [], [], shared: true);
		VendorTemplates local = SyntheticVendors.Memory("local", [], [], [], driverAssembly: _thisAssembly);

		// Act
		IReadOnlySet<string> ofLocal = sets.Of(local, [shared, local]);
		IReadOnlySet<string> sharedWithFolder = sets.Of(shared, [shared, local]);
		IReadOnlySet<string> sharedWithoutFolder = sets.Of(shared, [shared]);

		// Assert
		Assert.Contains(LOCAL_PLATFORM, ofLocal);
		Assert.DoesNotContain("linux", ofLocal);
		Assert.DoesNotContain(LOCAL_PLATFORM, sharedWithFolder);
		Assert.Contains("linux", sharedWithFolder);
		Assert.Contains(LOCAL_PLATFORM, sharedWithoutFolder);
		Assert.Contains(LOCAL_PLATFORM, sets.Default);
	}

	private static void AddLocalDriver(IDriversBuilder drivers)
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller();
		using ServiceProvider provider = services.BuildServiceProvider();
		Assert.True(provider.GetRequiredService<DeviceDriverRegistry>().TryGetPlatform("generic", out PlatformDescriptor? generic));
		PlatformDescriptor platform = generic! with { Name = LOCAL_PLATFORM, Aliases = [] };
		_ = drivers.Add("Drivers.Tests", new DriverDefinition("Tests", platform, static description => new LocalDriver(description)));
	}

	private sealed class LocalDriver(PlatformDescriptor description) : DeviceDriver(description);
}
