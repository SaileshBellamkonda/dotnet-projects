// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Guards that every suppressed NuGet audit advisory says why it is suppressed.
/// </summary>
/// <remarks>
/// An advisory fails the release build on purpose (<c>docs/dev/ci.md</c>, "NuGet audit advisories"). A suppression
/// without a reason would stay after the reason has gone.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class AuditSuppressionRuleTests
{
	/// <summary>
	/// Verifies that each suppression of the shared build files has a comment directly above it.
	/// </summary>
	[Fact]
	public void Suppressions_OfTheSharedBuildFiles_ShouldBeExplained()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string[] files =
		[
			Path.Combine(root, "Directory.Packages.props"),
			Path.Combine(root, "Directory.Build.props"),
			.. Directory.EnumerateFiles(Path.Combine(root, "build"), "*.props"),
		];

		// Act
		List<string> violations = [.. files.SelectMany(file => FindViolations(XDocument.Load(file))
			.Select(id => $"{Path.GetRelativePath(root, file)}: {id}"))];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Audit suppressions without a comment directly above", violations));
	}

	/// <summary>
	/// Control: a suppression passes with a comment directly above it and is reported without one.
	/// </summary>
	/// <param name="content">The content of the item group.</param>
	/// <param name="expected">The number of violations.</param>
	[Theory]
	[InlineData("""<!-- Package X: not reachable; remove with 2.0. --><NuGetAuditSuppress Include="a" />""", 0)]
	[InlineData("""<NuGetAuditSuppress Include="a" />""", 1)]
	[InlineData("""<!-- --><NuGetAuditSuppress Include="a" />""", 1)]
	[InlineData("""<!-- For a only. --><NuGetAuditSuppress Include="a" /><NuGetAuditSuppress Include="b" />""", 1)]
	public void Rule_ReportsASuppressionWithoutAComment(string content, int expected)
		=> Assert.Equal(expected, FindViolations(XDocument.Parse($"<Project><ItemGroup>{content}</ItemGroup></Project>")).Count);

	private static List<string> FindViolations(XDocument document)
		=> [.. document.Descendants("NuGetAuditSuppress")
			.Where(static item => item.PreviousNode is not XComment comment || string.IsNullOrWhiteSpace(comment.Value))
			.Select(static item => item.Attribute("Include")?.Value ?? item.ToString())];
}
