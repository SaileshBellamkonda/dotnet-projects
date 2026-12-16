// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Keeps the one project that Dependabot reads for NuGet updates in step with the central package versions.
/// </summary>
/// <remarks>
/// A package the project does not reference gets no update, and nothing else would report that.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class DependabotDiscoveryRuleTests
{
	private const string DISCOVERY_FOLDER = "build/dependabot";

	/// <summary>
	/// Verifies that the discovery project references every package that has a central version, and no other.
	/// </summary>
	[Fact]
	public void DiscoveryProject_ShouldReferenceEveryCentrallyVersionedPackage()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		string[] versioned = PackageIds(Path.Combine(root, "Directory.Packages.props"), "PackageVersion");
		string[] referenced = PackageIds(Path.Combine(root, DISCOVERY_FOLDER, "DependabotDiscovery.csproj"), "PackageReference");

		// Assert
		Assert.NotEmpty(versioned);

		string[] violations =
		[
			.. versioned.Except(referenced, StringComparer.OrdinalIgnoreCase).Select(static id => $"{id} has a version and no reference: add it"),
			.. referenced.Except(versioned, StringComparer.OrdinalIgnoreCase).Select(static id => $"{id} is referenced and has no version: remove it"),
		];
		Assert.True(violations.Length == 0, ViolationMessage.Describe($"Edit {DISCOVERY_FOLDER}/DependabotDiscovery.csproj", violations));
	}

	/// <summary>
	/// Verifies that Dependabot reads the folder of the discovery project for its NuGet updates.
	/// </summary>
	[Fact]
	public void Dependabot_ShouldReadTheDiscoveryProjectForNuGet()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		string configuration = File.ReadAllText(Path.Combine(root, ".github", "dependabot.yml")).ReplaceLineEndings("\n");

		// Assert
		Assert.Contains($"- package-ecosystem: nuget\n    directory: /{DISCOVERY_FOLDER}\n", configuration, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that no solution claims the discovery project: Dependabot then reads the whole solution again.
	/// </summary>
	[Fact]
	public void Solution_ShouldNotListTheDiscoveryProject()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		string solution = File.ReadAllText(Path.Combine(root, ProjectReferenceGraph.SOLUTION_FILE_NAME));

		// Assert
		Assert.DoesNotContain(DISCOVERY_FOLDER, solution.Replace('\\', '/'), StringComparison.Ordinal);
	}

	private static string[] PackageIds(string file, string item) =>
	[
		.. XDocument.Load(file)
			.Descendants(item)
			.Select(static element => element.Attribute("Include")!.Value)
			.Distinct(StringComparer.OrdinalIgnoreCase)
			.Order(StringComparer.OrdinalIgnoreCase),
	];
}
