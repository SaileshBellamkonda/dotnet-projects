// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Conformance;

namespace GoldBull.NetTiller.Templates.TextExtract.Bundle;

/// <summary>
/// Pins the rule for the platform file of the shared bundle at each state of the move of a vendor, with synthetic registries: the platforms of the drivers of the default registry whose defining assembly has no folder of vendor templates.
/// The same cases are pinned in the aggregate tests of the umbrella package for the copy of the rule that lives there.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SharedPlatformRuleTests
{
	private static readonly HashSet<string> _none = new(StringComparer.Ordinal);

	private static Dictionary<string, string[]> Registry(bool withNokia) =>
		new(StringComparer.Ordinal)
		{
			["Core"] = ["linux", "generic"],
			["Drivers.Alpha"] = ["acme_os", "acme_ng"],
			["Drivers.Nokia"] = withNokia ? ["nokia_srl"] : [],
		};

	/// <summary>State 0, no vendor project: every platform of the default drivers.</summary>
	[Fact]
	public void State0_NoVendorProject_ExpectsEveryDefaultDriverPlatform()
	{
		// Act
		string[] expected = SharedPlatformExpectation.Expected(new Dictionary<string, string[]> { ["Core"] = ["linux", "generic"] }, _none);

		// Assert
		Assert.Equal(["generic", "linux"], expected);
	}

	/// <summary>State 1, the driver of a vendor is in the registry and its templates are still in the shared bundle (no templates folder): its platforms are still expected in the shared file.</summary>
	[Fact]
	public void State1_TheVendorHasNoTemplatesFolderYet_ExpectsItsPlatformsToo()
	{
		// Act
		string[] expected = SharedPlatformExpectation.Expected(Registry(withNokia: false), _none);

		// Assert
		Assert.Equal(["acme_ng", "acme_os", "generic", "linux"], expected);
	}

	/// <summary>State 2, the templates of the vendor have moved (its assembly has a templates folder): its platforms are no longer expected in the shared file.</summary>
	[Fact]
	public void State2_TheVendorHasATemplatesFolder_ExcludesItsPlatforms()
	{
		// Act
		string[] expected = SharedPlatformExpectation.Expected(Registry(withNokia: false), new HashSet<string>(["Drivers.Alpha"], StringComparer.Ordinal));

		// Assert
		Assert.Equal(["generic", "linux"], expected);
	}

	/// <summary>A vendor that never gets a templates folder keeps its platform in the shared file, while another vendor has moved.</summary>
	[Fact]
	public void AVendorWithoutATemplatesFolder_KeepsItsPlatformInTheSharedFile()
	{
		// Act
		string[] expected = SharedPlatformExpectation.Expected(Registry(withNokia: true), new HashSet<string>(["Drivers.Alpha"], StringComparer.Ordinal));

		// Assert
		Assert.Equal(["generic", "linux", "nokia_srl"], expected);
	}

	/// <summary>Verifies that the scan finds the vendor projects that have a templates folder next to the project file, and skips the umbrella project, a vendor project without the folder, a longer project name and a project outside the vendor root.</summary>
	[Fact]
	public void VendorAssembliesWithTemplates_FindsOnlyVendorProjectsWithATemplatesFolder()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		_ = directory.WriteText("src/nettiller/Drivers/NetTiller.Drivers.csproj", "<Project />");
		_ = directory.WriteText("src/nettiller/Drivers/templates/index.textextract-catalog", "catalog 1\n");
		_ = directory.WriteText("src/nettiller/Drivers/Acme/NetTiller.Drivers.Acme.csproj", "<Project />");
		_ = directory.WriteText("src/nettiller/Drivers/Acme/templates/index.textextract-catalog", "catalog 1\n");
		_ = directory.WriteText("src/nettiller/Drivers/Zeta/NetTiller.Drivers.Zeta.csproj", "<Project />");
		_ = directory.WriteText("src/nettiller/Drivers/Nokia/NetTiller.Drivers.Nokia.csproj", "<Project />");
		_ = directory.WriteText("src/nettiller/Drivers/Long/NetTiller.Drivers.Long.Extra.csproj", "<Project />");
		_ = directory.WriteText("src/nettiller/Drivers/Long/templates/index.textextract-catalog", "catalog 1\n");
		_ = directory.WriteText("src/nettiller/Drivers/Zeta/templates/index.textextract-catalog", "catalog 1\n");
		_ = directory.WriteText("src/elsewhere/NetTiller.Drivers.Other.csproj", "<Project />");
		_ = directory.WriteText("src/elsewhere/templates/index.textextract-catalog", "catalog 1\n");

		// Act
		IReadOnlySet<string> found = SharedPlatformExpectation.VendorAssembliesWithTemplates(directory.FullPath);

		// Assert
		Assert.Equal(["GoldBull.NetTiller.Drivers.Acme", "GoldBull.NetTiller.Drivers.Zeta"], found.Order(StringComparer.Ordinal));
	}

	/// <summary>Verifies, with a driver that this test assembly defines, that the rule groups the drivers of a registry by the assembly that defines each: the driver is excluded when this assembly has a templates folder and expected when it has none.</summary>
	[Fact]
	public void OfRegistry_GroupsADriverUnderTheAssemblyThatDefinesIt()
	{
		// Arrange
		string thisAssembly = typeof(SharedPlatformRuleTests).Assembly.GetName().Name!;
		Assert.True(AllDrivers.Registry.TryGetPlatform("generic", out PlatformDescriptor? generic));
		PlatformDescriptor platform = generic! with { Name = "synthetic_os", Aliases = [] };
		DeviceDriverRegistry registry = TestRegistries.Build(drivers => drivers.AddDriver(platform, () => new LocalDriver(platform)));

		// Act
		string[] withoutFolder = SharedPlatformExpectation.OfRegistry(registry, _none);
		string[] withFolder = SharedPlatformExpectation.OfRegistry(registry, new HashSet<string>([thisAssembly], StringComparer.Ordinal));

		// Assert
		Assert.Contains("synthetic_os", withoutFolder);
		Assert.Contains("linux", withoutFolder);
		Assert.DoesNotContain("synthetic_os", withFolder);
		Assert.Contains("linux", withFolder);
	}

	/// <summary>Verifies that the folders that the scan reads exist in this repository, so that a wrong constant cannot make the scan find nothing and pass.</summary>
	[Fact]
	public void TheScan_ReadsFoldersThatExistInThisRepository()
	{
		// Arrange
		string root = SharedPlatformExpectation.FindRepositoryRoot();

		// Assert
		Assert.True(File.Exists(Path.Combine(root, "src", "nettiller", "Drivers", "NetTiller.Drivers.csproj")));
	}

	private sealed class LocalDriver(PlatformDescriptor description) : DeviceDriver(description);
}
