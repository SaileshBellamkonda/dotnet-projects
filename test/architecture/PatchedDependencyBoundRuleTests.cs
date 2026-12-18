// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that <c>DTFx.Core</c>, which patches its Durable Task libraries through private reflection, states an upper
/// bound for them in its package.
/// </summary>
/// <remarks>
/// With the bound, a consumer who raises one of the libraries gets warning NU1608 at restore, which still succeeds
/// unless warnings are errors. The check at worker start remains what stops an incompatible pair.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class PatchedDependencyBoundRuleTests
{
	private const string PROJECT_PATH = "src/dtfx/Core/DTFx.Core.csproj";

	private const string PACKAGE_ID = "GoldBull.DTFx.Core";

	private static readonly ImmutableArray<string> _patched = ["LLL.DurableTask.Worker", "Microsoft.Azure.DurableTask.Core"];

	/// <summary>
	/// Verifies that each patched library has a central version range from a version property up to the next minor, and
	/// that the project takes it unchanged.
	/// </summary>
	[Fact]
	public void PatchedLibraries_ShouldBeBoundedBelowTheNextMinor()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations = FindViolations(
			XDocument.Load(Path.Combine(root, PROJECT_PATH)),
			XDocument.Load(Path.Combine(root, "Directory.Packages.props")));

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("A patched library is not bounded", violations));
	}

	/// <summary>
	/// Verifies that the package check expects the ranges that the central file declares.
	/// </summary>
	[Fact]
	public void PackageList_ShouldNameTheCentralRanges()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		XDocument central = XDocument.Load(Path.Combine(root, "Directory.Packages.props"));
		JsonNode? listed = JsonNode.Parse(File.ReadAllText(Path.Combine(root, PackageContentRules.MANIFEST_PATH)))!["packages"]![PACKAGE_ID];

		// Act and assert
		Assert.All(_patched, id =>
		{
			string? range = listed?["dependencies"]?[id]?.GetValue<string>();
			Assert.NotNull(range);
			Assert.Equal(Resolve(VersionOf(central, id), central), range.Replace(" ", string.Empty, StringComparison.Ordinal));
		});
	}

	/// <summary>
	/// Control: a bounded entry passes, and an exact version, an open range, a wrong upper bound, a lower bound that is
	/// not a property and a reference that sets its own version are reported.
	/// </summary>
	/// <param name="range">The central <c>Version</c> of the library.</param>
	/// <param name="reference">An extra attribute of the project reference, or an empty string.</param>
	/// <param name="expected">The number of violations.</param>
	[Theory]
	[InlineData("[$(Lib),1.7.0)", "", 0)]
	[InlineData("$(Lib)", "", 1)]
	[InlineData("[$(Lib),)", "", 1)]
	[InlineData("[$(Lib),1.7.0]", "", 1)]
	[InlineData("[$(Lib),2.0.0)", "", 1)]
	[InlineData("[1.6.1,1.7.0)", "", 1)]
	[InlineData("[$(Lib),1.7.0)", "VersionOverride=\"1.9.0\"", 1)]
	public void Rule_ReportsALibraryThatIsNotBounded(string range, string reference, int expected)
	{
		// Arrange
		XDocument central = XDocument.Parse(
			$"""<Project><PropertyGroup><Lib>1.6.1</Lib></PropertyGroup><ItemGroup><PackageVersion Include="LLL.DurableTask.Worker" Version="{range}" /><PackageVersion Include="Microsoft.Azure.DurableTask.Core" Version="[$(Lib),1.7.0)" /></ItemGroup></Project>""");
		XDocument project = XDocument.Parse(
			$"""<Project><ItemGroup><PackageReference Include="LLL.DurableTask.Worker" {reference} /><PackageReference Include="Microsoft.Azure.DurableTask.Core" /></ItemGroup></Project>""");

		// Act
		List<string> violations = FindViolations(project, central);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	private static List<string> FindViolations(XDocument project, XDocument central)
	{
		List<string> violations = [];
		foreach (string id in _patched)
		{
			string? declared = VersionOf(central, id)?.Replace(" ", string.Empty, StringComparison.Ordinal);
			string? property = declared is ['[', '$', ..] ? declared[1..declared.IndexOf(',', StringComparison.Ordinal)] : null;
			Version? lower = Version.TryParse(Resolve(property, central), out Version? parsed) ? parsed : null;
			if (lower is null || !string.Equals(Resolve(declared, central), $"[{lower},{lower.Major}.{lower.Minor + 1}.0)", StringComparison.Ordinal))
			{
				violations.Add($"{id}: the central version is '{declared}', expected a range from a version property to the next minor");
			}

			XElement? reference = project.Descendants("PackageReference")
				.FirstOrDefault(element => string.Equals(element.Attribute("Include")?.Value, id, StringComparison.Ordinal));
			if (reference is null || reference.Attribute("Version") is not null || reference.Attribute("VersionOverride") is not null)
			{
				violations.Add($"{id}: {PROJECT_PATH} must reference it without a version of its own");
			}
		}

		return violations;
	}

	private static string? VersionOf(XDocument central, string id)
		=> central.Descendants("PackageVersion")
			.FirstOrDefault(element => string.Equals(element.Attribute("Include")?.Value, id, StringComparison.Ordinal))?
			.Attribute("Version")?.Value;

	/// <summary>
	/// Replaces the <c>$(Name)</c> properties of a value with the ones the central file declares.
	/// </summary>
	/// <param name="value">The value, or <see langword="null"/>.</param>
	/// <param name="central">The central package file.</param>
	/// <returns>The value without spaces, or <see langword="null"/>.</returns>
	private static string? Resolve(string? value, XDocument central)
		=> value is null
			? null
			: central.Descendants("PropertyGroup").Elements()
				.Aggregate(value, static (text, property) => text.Replace($"$({property.Name.LocalName})", property.Value.Trim(), StringComparison.Ordinal))
				.Replace(" ", string.Empty, StringComparison.Ordinal);
}
