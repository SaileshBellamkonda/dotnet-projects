// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;
using GoldBull.NetTiller.Drivers.Templates;

namespace GoldBull.NetTiller.Drivers;

/// <summary>
/// Tests of the exclusion of the vendor folders from the default item globs of the projects that hold them: the vendor projects and their test projects are nested inside the folders of the umbrella project and of its aggregate test project, so a
/// folder that is not removed from the globs is compiled twice, once by the vendor and once by the project around it.
/// </summary>
/// <remarks>
/// <para>
/// The tree tests read the project files of the repository from the disk and judge them against the vendor folders that exist, so a vendor that moves in without its exclusion fails here by name before the duplicate types fail the build. The rule is
/// proved on synthetic project files, with a vendor that is complete, one that lacks one item type, one that is missing and one that is only named alike.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VendorFolderExcludesTests
{
	private const string UMBRELLA_PROJECT = "src/nettiller/Drivers/NetTiller.Drivers.csproj";

	private static readonly string[] _itemTypes = ["Compile", "Content", "EmbeddedResource", "None", "Resource"];

	/// <summary>
	/// Verifies, on the tree, that the project of the umbrella package removes the folder of every vendor project from each of the five default item globs.
	/// </summary>
	[Fact]
	public void UmbrellaProject_OnTheTree_RemovesEveryVendorFolderFromEveryDefaultItemGlob()
	{
		// Arrange
		string root = VendorFolderLayout.FindRepositoryRoot();
		string[] vendors = VendorNames(root);

		// Act
		string[] missing = [.. FindMissingExcludes(File.ReadAllText(VendorFolderLayout.Combine(root, UMBRELLA_PROJECT)), vendors)];

		// Assert
		Assert.Equal(["Arista", "Cisco", "Fortinet", "Frr", "Huawei", "Juniper", "Linux", "MikroTik", "Nokia", "PaloAlto", "Vyos"], vendors.Order(StringComparer.Ordinal));
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies, on the tree, that the aggregate test project removes the folder of every vendor test project from each of the five default item globs.
	/// </summary>
	[Fact]
	public void AggregateTestProject_OnTheTree_RemovesEveryVendorFolderFromEveryDefaultItemGlob()
	{
		// Arrange
		string root = VendorFolderLayout.FindRepositoryRoot();
		string[] vendors = VendorNames(root);

		// Act
		string[] missing = [.. FindMissingExcludes(File.ReadAllText(VendorFolderLayout.Combine(root, VendorFolderLayout.AGGREGATE_TEST_PROJECT)), vendors)];

		// Assert
		Assert.NotEmpty(vendors);
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies, on the tree, that every vendor project has its test project in the mirror folder below the folder of the aggregate test project, named after the vendor project and the suffix of a test project.
	/// </summary>
	[Fact]
	public void EveryVendorProject_OnTheTree_HasATestProjectInTheMirrorFolder()
	{
		// Arrange
		string root = VendorFolderLayout.FindRepositoryRoot();
		string[] vendors = VendorNames(root);

		// Act
		string[] withoutTests = [.. vendors.Where(vendor => !File.Exists(VendorFolderLayout.Combine(root, $"test/nettiller/Drivers/{vendor}/NetTiller.Drivers.{vendor}.Tests.csproj")))];

		// Assert
		Assert.NotEmpty(vendors);
		Assert.Empty(withoutTests);
	}

	/// <summary>
	/// Verifies that the assembly of the umbrella package compiles no source of a vendor: it defines no type in the namespace of any vendor project on the disk, and no type that its own namespaces reach through a vendor folder.
	/// </summary>
	[Fact]
	public void UmbrellaAssembly_OnTheTree_DefinesNoTypeOfAVendorNamespace()
	{
		// Arrange
		string root = VendorFolderLayout.FindRepositoryRoot();
		string[] vendors = VendorNames(root);

		// Act
		string[] foreign =
		[
			.. typeof(UmbrellaDriverExtensions).Assembly.GetTypes()
				.Where(type => vendors.Any(vendor => type.Namespace is { } ns && (ns == $"GoldBull.NetTiller.Drivers.{vendor}" || ns.StartsWith($"GoldBull.NetTiller.Drivers.{vendor}.", StringComparison.Ordinal))))
				.Select(static type => type.FullName!),
		];

		// Assert
		Assert.NotEmpty(vendors);
		Assert.Empty(foreign);
	}

	/// <summary>
	/// Verifies that a project file that removes the folder of the vendor from all five item globs has no finding, whether the vendor is alone in a list or one of several, and that a project with no vendor has none either.
	/// </summary>
	/// <param name="removes">The value of the <c>Remove</c> attribute that every item glob carries.</param>
	/// <param name="vendors">The vendors the project file is judged against, joined with a comma.</param>
	[Theory]
	[InlineData("MikroTik\\**\\*", "MikroTik")]
	[InlineData("Cisco\\**\\*;MikroTik\\**\\*", "MikroTik")]
	[InlineData("MikroTik\\**\\*;Cisco\\**\\*", "MikroTik,Cisco")]
	[InlineData("MikroTik\\**\\*", "")]
	public void FindMissingExcludes_WhenEveryGlobRemovesTheVendor_HasNoFinding(string removes, string vendors)
	{
		// Arrange
		string project = ProjectWith(_itemTypes.ToDictionary(static type => type, _ => removes, StringComparer.Ordinal));

		// Act
		List<string> missing = FindMissingExcludes(project, string.IsNullOrEmpty(vendors) ? [] : vendors.Split(','));

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that a glob that lacks the vendor is a finding that names the glob and the vendor, for each of the five globs alone: the exclusion of the folder must hold for sources, content, embedded resources, other files and resources.
	/// </summary>
	/// <param name="lacking">The item type whose glob lacks the vendor.</param>
	[Theory]
	[InlineData("Compile")]
	[InlineData("Content")]
	[InlineData("EmbeddedResource")]
	[InlineData("None")]
	[InlineData("Resource")]
	public void FindMissingExcludes_WhenOneGlobLacksTheVendor_ReportsThatGlob(string lacking)
	{
		// Arrange
		Dictionary<string, string> removes = _itemTypes.ToDictionary(static type => type, static _ => "MikroTik\\**\\*", StringComparer.Ordinal);
		removes[lacking] = "Cisco\\**\\*";

		// Act
		List<string> missing = FindMissingExcludes(ProjectWith(removes), ["MikroTik"]);

		// Assert
		Assert.Equal([$"{lacking} does not remove 'MikroTik\\**\\*'"], missing);
	}

	/// <summary>
	/// Verifies that a project file with no exclusion at all is a finding for every glob of every vendor, in the order of the vendors and of the globs, and that a folder that is only named like the vendor, a blanket pattern and a pattern of another case are not the exclusion.
	/// </summary>
	[Fact]
	public void FindMissingExcludes_WithNoExclusionOrOnlyLookAlikes_ReportsEveryGlobOfEveryVendor()
	{
		// Arrange
		string[] lookAlikes = ["MikroTikX\\**\\*", "Mikrotik\\**\\*", "**\\*", "MikroTik\\*", "MikroTik\\**\\*.cs", "MikroTik"];
		string project = ProjectWith(_itemTypes.ToDictionary(static type => type, _ => string.Join(';', lookAlikes), StringComparer.Ordinal));

		// Act
		List<string> missing = FindMissingExcludes(project, ["Cisco", "MikroTik"]);

		// Assert
		Assert.Equal(10, missing.Count);
		Assert.Equal("Compile does not remove 'Cisco\\**\\*'", missing[0]);
		Assert.Equal("Resource does not remove 'Cisco\\**\\*'", missing[4]);
		Assert.Equal("Compile does not remove 'MikroTik\\**\\*'", missing[5]);
		Assert.Equal("Resource does not remove 'MikroTik\\**\\*'", missing[9]);
	}

	/// <summary>
	/// Verifies that a project file with several item groups is read as a whole: a vendor that is removed from one glob in one group and from another glob in a second group is complete.
	/// </summary>
	[Fact]
	public void FindMissingExcludes_WithTheExclusionsInSeveralItemGroups_ReadsThemAll()
	{
		// Arrange
		string project = """
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<Compile Remove="Cisco\**\*" />
					<Content Remove="Cisco\**\*" />
					<EmbeddedResource Remove="Cisco\**\*;MikroTik\**\*" />
					<None Remove="Cisco\**\*;MikroTik\**\*" />
					<Resource Remove="Cisco\**\*;MikroTik\**\*" />
				</ItemGroup>
				<ItemGroup>
					<Compile Remove="MikroTik\**\*" />
					<Content Remove="MikroTik\**\*" />
				</ItemGroup>
			</Project>
			""";

		// Act
		List<string> missing = FindMissingExcludes(project, ["Cisco", "MikroTik"]);

		// Assert
		Assert.Empty(missing);
	}

	/// <summary>
	/// Verifies that an item that includes the folder of the vendor and has no <c>Remove</c> attribute is not an exclusion, so a project that compiles the folder on purpose is a finding for all five globs.
	/// </summary>
	[Fact]
	public void FindMissingExcludes_WithAnItemThatIncludesTheVendorFolder_DoesNotCountItAsAnExclusion()
	{
		// Arrange
		string project = """
			<Project Sdk="Microsoft.NET.Sdk">
				<ItemGroup>
					<Compile Include="Beta\**\*" />
					<Content Include="Beta\**\*" />
				</ItemGroup>
			</Project>
			""";

		// Act
		List<string> missing = FindMissingExcludes(project, ["Beta"]);

		// Assert
		Assert.Equal(5, missing.Count);
		Assert.Equal("Compile does not remove 'Beta\\**\\*'", missing[0]);
	}

	// The names of the vendor projects on the disk.
	private static string[] VendorNames(string root) => [.. VendorProjects.OnDisk(VendorFolderLayout.Combine(root, VendorFolderLayout.VENDOR_ROOT)).Select(static vendor => vendor.Name)];

	// A project file with one item per item type that removes the given globs.
	private static string ProjectWith(IReadOnlyDictionary<string, string> removes) =>
		new XDocument(new XElement("Project", new XAttribute("Sdk", "Microsoft.NET.Sdk"), new XElement("ItemGroup", removes.Select(static pair => new XElement(pair.Key, new XAttribute("Remove", pair.Value)))))).ToString();

	/// <summary>Finds the item globs of a project file that do not remove the folder of a vendor.</summary>
	/// <param name="projectXml">The text of the project file.</param>
	/// <param name="vendors">The vendors, by the name of their folder.</param>
	/// <returns>One finding for each vendor and each of the five item types whose <c>Remove</c> attributes, read over all item groups, do not list the pattern <c>Vendor\**\*</c> exactly; vendors in the given order, item types in the order of the five.</returns>
	private static List<string> FindMissingExcludes(string projectXml, IEnumerable<string> vendors)
	{
		XDocument project = XDocument.Parse(projectXml);
		List<string> missing = [];
		foreach (string vendor in vendors)
		{
			string pattern = vendor + "\\**\\*";
			foreach (string itemType in _itemTypes)
			{
				HashSet<string> removed = new(
					project.Descendants(itemType).Select(static item => item.Attribute("Remove")?.Value).OfType<string>().SelectMany(static value => value.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)),
					StringComparer.Ordinal);
				if (!removed.Contains(pattern))
				{
					missing.Add($"{itemType} does not remove '{pattern}'");
				}
			}
		}

		return missing;
	}
}
