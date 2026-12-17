// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

public partial class BuildSystemInvariantTests
{
	/// <summary>
	/// The repository-relative path of the file that declares the version and the API baseline of every package.
	/// </summary>
	private const string VERSION_PROPS_PATH = "Directory.Build.props";

	/// <summary>
	/// Verifies that the repository declares its API baseline once, empty or as a stable version that is not above the open one.
	/// </summary>
	/// <remarks>
	/// The baseline is the published version every package is validated against. It stays empty until a stable version is on nuget.org, so a value with a pre-release
	/// suffix or above the open version would point package validation at a package that cannot exist.
	/// </remarks>
	[Fact]
	public void ApiBaselineVersion_ShouldBeEmptyOrAStableVersionNotAboveTheOpenOne()
	{
		// Arrange
		XDocument versionProps = XDocument.Load(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, VERSION_PROPS_PATH));

		// Act
		List<string> problems = FindApiBaselineDeclarationProblems(versionProps);

		// Assert
		Assert.True(problems.Count == 0, ViolationMessage.Describe($"The API baseline in {VERSION_PROPS_PATH} is not valid", problems));
	}

	/// <summary>
	/// Verifies that the shared packaging props hand the API baseline to package validation, only for a packable project, only when the baseline is set and only in a
	/// continuous integration build.
	/// </summary>
	/// <remarks>
	/// A Release build packs, so a baseline that applied to a local build would restore the baseline package from nuget.org on every build and fail offline.
	/// </remarks>
	[Fact]
	public void ApiBaselineVersion_ShouldReachPackageValidationOnlyInAContinuousIntegrationBuild()
	{
		// Arrange
		XDocument shared = XDocument.Load(Path.Combine(ProjectReferenceGraph.Instance.RepositoryRoot, SDK_PROPS_PATH));

		// Act
		List<string> problems = FindApiBaselineMappingProblems(shared);

		// Assert
		Assert.True(problems.Count == 0, ViolationMessage.Describe($"The API baseline mapping in {SDK_PROPS_PATH} is not valid", problems));
	}

	/// <summary>
	/// Negative and positive control for the declaration rule: an empty value and a stable version at or below the open one pass; a missing, repeated, suffixed, malformed or
	/// too high value is reported.
	/// </summary>
	/// <param name="declaration">The property element lines inside the version group, or an empty string for none.</param>
	/// <param name="expectedProblem">A fragment of the problem the rule must report, or an empty string when the declaration is valid.</param>
	[Theory]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\"></ApiBaselineVersion>", "")]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\">3.0.0</ApiBaselineVersion>", "")]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\">2.9.4</ApiBaselineVersion>", "")]
	[InlineData("", "is not declared")]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\"></ApiBaselineVersion><ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\"></ApiBaselineVersion>", "2 times")]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\">3.0.0-alpha.2</ApiBaselineVersion>", "stable version")]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\">3.0</ApiBaselineVersion>", "stable version")]
	[InlineData("<ApiBaselineVersion Condition=\"'$(ApiBaselineVersion)' == ''\">3.0.1</ApiBaselineVersion>", "above")]
	[InlineData("<ApiBaselineVersion>3.0.0</ApiBaselineVersion>", "overridable")]
	public void ApiBaselineDeclarationRule_ShouldReportAnInvalidValue(string declaration, string expectedProblem)
	{
		// Arrange
		XDocument versionProps = XDocument.Parse(
			$"""
			<Project>
				<PropertyGroup>
					<MajorVersion Condition="'$(MajorVersion)' == ''">3</MajorVersion>
					<MinorVersion Condition="'$(MinorVersion)' == ''">0</MinorVersion>
					<PatchVersion Condition="'$(PatchVersion)' == ''">0</PatchVersion>
					{declaration}
				</PropertyGroup>
			</Project>
			""");

		// Act
		List<string> problems = FindApiBaselineDeclarationProblems(versionProps);

		// Assert
		if (string.IsNullOrEmpty(expectedProblem))
		{
			Assert.Empty(problems);
		}
		else
		{
			Assert.Contains(problems, problem => problem.Contains(expectedProblem, StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// Negative and positive control for the mapping rule: the one mapping the shared props carry passes, and a missing mapping, one outside the packable group and one
	/// without a guard are reported.
	/// </summary>
	/// <param name="group">The condition of the group that holds the mapping.</param>
	/// <param name="mapping">The mapping element, or an empty string for none.</param>
	/// <param name="expectedProblem">A fragment of the problem the rule must report, or an empty string when the mapping is valid.</param>
	[Theory]
	[InlineData("'$(IsPackable)' == 'true'", "<PackageValidationBaselineVersion Condition=\" '$(PackageValidationBaselineVersion)' == '' And '$(ApiBaselineVersion)' != '' And '$(ContinuousIntegrationBuild)' == 'true' \">$(ApiBaselineVersion)</PackageValidationBaselineVersion>", "")]
	[InlineData("'$(IsPackable)' == 'true'", "", "is not mapped")]
	[InlineData("'$(IsPackable)' == 'true'", "<PackageValidationBaselineVersion>$(ApiBaselineVersion)</PackageValidationBaselineVersion>", "without")]
	[InlineData("'$(IsPackable)' == 'true'", "<PackageValidationBaselineVersion Condition=\" '$(PackageValidationBaselineVersion)' == '' And '$(ApiBaselineVersion)' != '' \">$(ApiBaselineVersion)</PackageValidationBaselineVersion>", "ContinuousIntegrationBuild")]
	[InlineData("'$(IsPackable)' == 'true'", "<PackageValidationBaselineVersion Condition=\" '$(PackageValidationBaselineVersion)' == '' And '$(ContinuousIntegrationBuild)' == 'true' \">$(ApiBaselineVersion)</PackageValidationBaselineVersion>", "not empty")]
	[InlineData("'$(IsPackable)' == 'true'", "<PackageValidationBaselineVersion Condition=\" '$(ApiBaselineVersion)' != '' And '$(ContinuousIntegrationBuild)' == 'true' \">$(ApiBaselineVersion)</PackageValidationBaselineVersion>", "already set")]
	[InlineData("'$(IsPackable)' == 'true'", "<PackageValidationBaselineVersion Condition=\" '$(PackageValidationBaselineVersion)' == '' And '$(ApiBaselineVersion)' != '' And '$(ContinuousIntegrationBuild)' == 'true' \">3.0.0</PackageValidationBaselineVersion>", "$(ApiBaselineVersion)")]
	[InlineData("$(Configuration.StartsWith('Release'))", "<PackageValidationBaselineVersion Condition=\" '$(PackageValidationBaselineVersion)' == '' And '$(ApiBaselineVersion)' != '' And '$(ContinuousIntegrationBuild)' == 'true' \">$(ApiBaselineVersion)</PackageValidationBaselineVersion>", "IsPackable")]
	public void ApiBaselineMappingRule_ShouldReportAMissingOrUnguardedMapping(string group, string mapping, string expectedProblem)
	{
		// Arrange
		XDocument shared = XDocument.Parse(
			$"""
			<Project>
				<PropertyGroup Condition="{group}">
					<EnablePackageValidation Condition=" '$(EnablePackageValidation)' == '' ">true</EnablePackageValidation>
					{mapping}
				</PropertyGroup>
			</Project>
			""");

		// Act
		List<string> problems = FindApiBaselineMappingProblems(shared);

		// Assert
		if (string.IsNullOrEmpty(expectedProblem))
		{
			Assert.Empty(problems);
		}
		else
		{
			Assert.Contains(problems, problem => problem.Contains(expectedProblem, StringComparison.Ordinal));
		}
	}

	/// <summary>
	/// Finds what is wrong with the declaration of the API baseline in a version props document.
	/// </summary>
	/// <param name="versionProps">The document that declares the version and the baseline.</param>
	/// <returns>One line per problem; empty when the declaration is valid.</returns>
	private static List<string> FindApiBaselineDeclarationProblems(XDocument versionProps)
	{
		List<string> problems = [];
		List<XElement> declarations = [.. versionProps.Descendants("ApiBaselineVersion")];

		if (declarations.Count != 1)
		{
			problems.Add(declarations.Count == 0
				? "ApiBaselineVersion is not declared; declare it empty, so that setting it after the stable release is one edit"
				: $"ApiBaselineVersion is declared {declarations.Count} times; declare it once");

			return problems;
		}

		XElement declaration = declarations[0];

		if (Normalize(declaration.Attribute("Condition")?.Value) != "'$(ApiBaselineVersion)'==''")
		{
			problems.Add("ApiBaselineVersion is not overridable: guard it with Condition=\"'$(ApiBaselineVersion)' == ''\"");
		}

		string value = declaration.Value.Trim();

		if (value.Length == 0)
		{
			return problems;
		}

		if (!StableVersionPattern().IsMatch(value))
		{
			problems.Add($"ApiBaselineVersion is '{value}', which is not a stable version (major.minor.patch, no suffix)");

			return problems;
		}

		Version baseline = Version.Parse(value);
		Version open = new(
			int.Parse(versionProps.Descendants("MajorVersion").Single().Value.Trim(), System.Globalization.CultureInfo.InvariantCulture),
			int.Parse(versionProps.Descendants("MinorVersion").Single().Value.Trim(), System.Globalization.CultureInfo.InvariantCulture),
			int.Parse(versionProps.Descendants("PatchVersion").Single().Value.Trim(), System.Globalization.CultureInfo.InvariantCulture));

		if (baseline > open)
		{
			problems.Add($"ApiBaselineVersion {value} is above the open version {open}; a baseline is a version that is already published");
		}

		return problems;
	}

	/// <summary>
	/// Finds what is wrong with the mapping of the API baseline to package validation in the shared packaging props.
	/// </summary>
	/// <param name="shared">The shared props document.</param>
	/// <returns>One line per problem; empty when the mapping is valid.</returns>
	private static List<string> FindApiBaselineMappingProblems(XDocument shared)
	{
		List<string> problems = [];
		List<XElement> mappings = [.. shared.Descendants("PackageValidationBaselineVersion")];

		if (mappings.Count != 1)
		{
			problems.Add(mappings.Count == 0
				? "PackageValidationBaselineVersion is not mapped from ApiBaselineVersion"
				: $"PackageValidationBaselineVersion is set {mappings.Count} times; set it once");

			return problems;
		}

		XElement mapping = mappings[0];

		if (Normalize(mapping.Parent?.Attribute("Condition")?.Value) != "'$(IsPackable)'=='true'")
		{
			problems.Add("The mapping is not inside the group that applies to a project with IsPackable true");
		}

		if (mapping.Value.Trim() != "$(ApiBaselineVersion)")
		{
			problems.Add("The mapping value must be $(ApiBaselineVersion)");
		}

		string condition = Normalize(mapping.Attribute("Condition")?.Value);

		if (condition.Length == 0)
		{
			problems.Add("The mapping is set without a condition; guard it with the clauses below");

			return problems;
		}

		string[] clauses = ["'$(PackageValidationBaselineVersion)'==''", "'$(ApiBaselineVersion)'!=''", "'$(ContinuousIntegrationBuild)'=='true'"];
		string[] explanations =
		[
			"The mapping is overridable only when it checks that PackageValidationBaselineVersion is not already set",
			"The mapping must check that ApiBaselineVersion is not empty",
			"The mapping must be limited to a build with ContinuousIntegrationBuild true, so that an offline local Release build does not restore the baseline package",
		];

		for (int index = 0; index < clauses.Length; index++)
		{
			if (!condition.Contains(clauses[index], StringComparison.Ordinal))
			{
				problems.Add(explanations[index]);
			}
		}

		return problems;
	}

	[GeneratedRegex(@"^\d+\.\d+\.\d+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex StableVersionPattern();
}
