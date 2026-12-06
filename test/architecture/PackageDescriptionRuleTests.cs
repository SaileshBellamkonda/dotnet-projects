// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that every packable project overrides the generic NuGet <c>Description</c> fallback defined in the root
/// <c>Directory.Build.props</c> with text specific to that project.
/// </summary>
/// <remarks>
/// The fallback exists so a project that forgets a <c>Description</c> still packs instead of failing the build, but
/// that convenience is exactly what lets a generic description slip into a published package unnoticed. This test is
/// the machine-enforced backstop: it does not fix the metadata, it only proves that nothing packable is silently
/// relying on the fallback.
/// </remarks>
public class PackageDescriptionRuleTests
{
	/// <summary>
	/// The generic fallback text declared in the root <c>Directory.Build.props</c> for projects that do not set
	/// their own <c>Description</c>.
	/// </summary>
	private const string GENERIC_DESCRIPTION_FALLBACK = "Part of the GoldBull dotnet-projects solution.";

	/// <summary>
	/// Verifies that every packable <c>src/</c> project (excluding <see cref="ProjectTier.App"/> composition roots
	/// and any project that itself opts out with <c>IsPackable=false</c>) declares its own non-empty
	/// <c>Description</c>, distinct from the generic solution-wide fallback.
	/// </summary>
	/// <remarks>
	/// <see cref="ProjectTier.App"/> projects are composition roots that are never packed, so they are exempt
	/// outright. A project that declares <c>IsPackable=false</c> in its own file is detected structurally from its
	/// XML rather than by hardcoding project names, so the exemption automatically covers any project that opts out
	/// that way.
	/// </remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PackableProjects_ShouldOverrideTheGenericDescription()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations = [.. graph.Projects
			.Where(static project => project.Tier != ProjectTier.App)
			.Select(project => (Project: project, Document: XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))))
			.Where(static pair => !IsExplicitlyNotPackable(pair.Document))
			.Where(static pair => !HasOwnDescription(pair.Document))
			.Select(static pair => pair.Project.RelativePath)];

		// Assert
		Assert.True(
			violations.Count == 0,
			ViolationMessage.Describe("Packable projects still relying on the generic solution-wide Description fallback", violations));
	}

	/// <summary>
	/// Verifies that every packable library under <c>src/</c> has a <c>README.md</c> in its folder, which the build packs as the
	/// read-me of its package.
	/// </summary>
	/// <remarks>The one packable application is checked with the packed files, by <c>scripts/pwsh/Test-PackageContent.ps1</c>.</remarks>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PackableProjects_ShouldHaveAReadme()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;
		IEnumerable<string> packable = graph.Projects
			.Where(static project => project.Tier != ProjectTier.App)
			.Where(project => !IsExplicitlyNotPackable(XDocument.Load(Path.Combine(graph.RepositoryRoot, project.RelativePath))))
			.Select(static project => project.RelativePath);

		// Act
		List<string> violations = FindMissingReadmes(packable, file => File.Exists(Path.Combine(graph.RepositoryRoot, file)));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Packable projects without a README.md", violations));
	}

	/// <summary>
	/// Verifies that the read-me rule reports a project whose folder has none, and only that one.
	/// </summary>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ReadmeRule_ReportsAProjectWithoutOne()
	{
		// Act
		List<string> violations = FindMissingReadmes(
			["src/a/A.csproj", "src/b/B.csproj"],
			static file => string.Equals(file, "src/a/README.md", StringComparison.Ordinal));

		// Assert
		Assert.Equal(["src/b/B.csproj"], violations);
	}

	/// <summary>
	/// Names the projects whose folder holds no <c>README.md</c>.
	/// </summary>
	/// <param name="projects">Repository-relative project paths with forward slashes.</param>
	/// <param name="exists">Whether a repository-relative file exists.</param>
	/// <returns>The projects without one.</returns>
	private static List<string> FindMissingReadmes(IEnumerable<string> projects, Func<string, bool> exists)
		=> [.. projects.Where(project => !exists(project[..(project.LastIndexOf('/') + 1)] + "README.md"))];

	/// <summary>
	/// Reports whether a project's own file declares <c>IsPackable=false</c> literally.
	/// </summary>
	/// <param name="projectDocument">The loaded <c>.csproj</c> XML.</param>
	/// <returns><see langword="true"/> when the project opts out of packing in its own file.</returns>
	private static bool IsExplicitlyNotPackable(XDocument projectDocument)
		=> projectDocument
			.Descendants("IsPackable")
			.Any(static element => bool.TryParse(element.Value.Trim(), out bool isPackable) && !isPackable);

	/// <summary>
	/// Reports whether a project's own file declares a non-empty <c>Description</c> distinct from
	/// <see cref="GENERIC_DESCRIPTION_FALLBACK"/>.
	/// </summary>
	/// <param name="projectDocument">The loaded <c>.csproj</c> XML.</param>
	/// <returns><see langword="true"/> when the project has overridden the generic fallback with its own text.</returns>
	private static bool HasOwnDescription(XDocument projectDocument)
		=> projectDocument
			.Descendants("Description")
			.Any(static element =>
				!string.IsNullOrWhiteSpace(element.Value)
				&& !string.Equals(element.Value.Trim(), GENERIC_DESCRIPTION_FALLBACK, StringComparison.Ordinal));
}
