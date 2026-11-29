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
