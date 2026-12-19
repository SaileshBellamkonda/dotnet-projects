// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards where the license, tag and project address metadata of the NuGet packages comes from.
/// </summary>
/// <remarks>
/// Published metadata cannot be edited on nuget.org, so a wrong value stays with its version. The values belong in
/// the shared build files, where one change reaches every package.
/// </remarks>
public class PackageMetadataRuleTests
{
	/// <summary>
	/// The shared build file that declares the package metadata, relative to the repository root.
	/// </summary>
	private const string PACKAGING_PROPS = "build/AfterMicrosoftNetSdkProps.props";

	/// <summary>
	/// The SPDX identifier of each license title the <c>LICENSE</c> file may carry. A license that is not listed fails
	/// the rule, so a license change cannot keep the old identifier.
	/// </summary>
	private static readonly KeyValuePair<string, string>[] SPDX_IDS_BY_LICENSE_TITLE = [new("MIT License", "MIT")];

	/// <summary>
	/// The metadata properties that a project file must not set.
	/// </summary>
	private static readonly string[] CENTRAL_PROPERTIES =
		["PackageTags", "PackageLicenseExpression", "PackageLicenseFile", "PackageProjectUrl"];

	/// <summary>
	/// The top-level folders whose <c>Directory.Build.props</c> files take part in the build.
	/// </summary>
	private static readonly string[] PROJECT_FOLDERS = ["src", "test", "benchmark", "samples"];

	/// <summary>
	/// Verifies that the packages declare the license of the <c>LICENSE</c> file as an SPDX expression and not as a
	/// packed license file.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Packages_ShouldDeclareTheLicenseAsAnSpdxExpression()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string title = File.ReadLines(Path.Combine(root, "LICENSE")).First();
		string? spdxId = SPDX_IDS_BY_LICENSE_TITLE
			.Where(pair => title.Contains(pair.Key, StringComparison.Ordinal))
			.Select(static pair => pair.Value)
			.SingleOrDefault();
		Assert.True(spdxId is not null, $"The LICENSE file starts with '{title}', which has no known SPDX identifier.");
		XDocument props = XDocument.Load(Path.Combine(root, PACKAGING_PROPS));

		// Act
		List<string> violations = [];
		List<string> expressions = [.. props.Descendants("PackageLicenseExpression").Select(static element => element.Value.Trim())];
		if (expressions is not [string declared] || !string.Equals(declared, spdxId, StringComparison.Ordinal))
		{
			violations.Add($"PackageLicenseExpression must be declared once, as {spdxId}");
		}

		violations.AddRange(props
			.Descendants("PackageLicenseFile")
			.Select(static element => $"PackageLicenseFile must not be set (found '{element.Value.Trim()}')"));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe($"License metadata in {PACKAGING_PROPS}", violations));
	}

	/// <summary>
	/// Verifies that no packable project file sets the license, tag or project address properties itself.
	/// </summary>
	/// <remarks>A <c>Directory.Build.props</c> of a product family may still set tags.</remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PackableProjects_ShouldNotSetSharedMetadata()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = [.. graph.Projects
			.Where(static project => project.Tier != ProjectTier.App)
			.Select(project => (project.RelativePath, Document: XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))))
			.Where(static pair => !IsExplicitlyNotPackable(pair.Document))
			.SelectMany(static pair => CENTRAL_PROPERTIES
				.Where(property => pair.Document.Descendants(property).Any())
				.Select(property => $"{pair.RelativePath} sets {property}"))];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Project files that set shared package metadata", violations));
	}

	/// <summary>
	/// Verifies that the only assignment of <c>PackageProjectUrl</c> is the fallback to the repository address in the
	/// target <c>SetFallbackPackageProjectUrl</c>.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PackageProjectUrl_ShouldOnlyFallBackToTheRepositoryUrl()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> assignments = [.. FindBuildFiles(root)
			.SelectMany(file => XDocument.Load(file)
				.Descendants("PackageProjectUrl")
				.Select(element => $"{Path.GetRelativePath(root, file).Replace('\\', '/')}: {element.Parent?.Parent?.Attribute("Name")?.Value}: {element.Value.Trim()}"))];

		// Assert
		Assert.Equal([$"{PACKAGING_PROPS}: SetFallbackPackageProjectUrl: $(RepositoryUrl)"], assignments);
	}

	/// <summary>
	/// Lists the files under <c>build/</c> and the <c>Directory.Build.props</c> files of the repository.
	/// </summary>
	/// <param name="root">The repository root.</param>
	/// <returns>The absolute file paths.</returns>
	private static IEnumerable<string> FindBuildFiles(string root)
		=> Directory.EnumerateFiles(Path.Combine(root, "build"), "*", SearchOption.AllDirectories)
			.Where(static file => file.EndsWith(".props", StringComparison.Ordinal) || file.EndsWith(".targets", StringComparison.Ordinal))
			.Concat(PROJECT_FOLDERS
				.SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "Directory.Build.props", SearchOption.AllDirectories)))
			.Append(Path.Combine(root, "Directory.Build.props"));

	/// <summary>
	/// Reports whether a project's own file declares <c>IsPackable=false</c> literally.
	/// </summary>
	/// <param name="projectDocument">The loaded <c>.csproj</c> XML.</param>
	/// <returns><see langword="true"/> when the project opts out of packing in its own file.</returns>
	private static bool IsExplicitlyNotPackable(XDocument projectDocument)
		=> projectDocument
			.Descendants("IsPackable")
			.Any(static element => bool.TryParse(element.Value.Trim(), out bool isPackable) && !isPackable);
}
