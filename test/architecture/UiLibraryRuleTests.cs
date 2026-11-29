// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Holds the repository to <see cref="UiLibraryRules"/>, and proves with samples that the rule reports what it should
/// and nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class UiLibraryRuleTests
{
	/// <summary>
	/// Verifies that no judged file names the library.
	/// </summary>
	[Fact]
	public void Repository_ShouldNotNameTheLibraryThatWasRemoved()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. UiLibraryRules.Enumerate(root)
				.SelectMany(path => UiLibraryRules.Scan(path, RepositoryFiles.ReadText(root, path) ?? string.Empty))
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Files that name a component library the UI does not use", violations));
	}

	/// <summary>
	/// Verifies that the scan sees every kind of file it is meant to, so that it cannot pass on an empty or a partial set.
	/// </summary>
	[Fact]
	public void Scan_ShouldSeeThePinsAndTheProjectSourceStyleAndScriptFiles()
	{
		// Act
		IReadOnlyList<string> files = UiLibraryRules.Enumerate(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Assert
		Assert.Contains(UiLibraryRules.PACKAGE_VERSIONS, files);
		Assert.Contains("src/foundation/Ui/Ui.csproj", files);
		Assert.Contains("src/foundation/Ui/Components/ConfirmDialog.razor", files);
		Assert.Contains("src/foundation/Ui/wwwroot/ui.css", files);
		Assert.Contains("src/foundation/Ui/Shell/wwwroot/shell.js", files);
		Assert.Contains("test/architecture/Architecture.Tests.csproj", files);
		Assert.Contains(files, static path => path.StartsWith("build/", StringComparison.Ordinal) && path.EndsWith(".props", StringComparison.Ordinal));
		Assert.Contains(files, static path => path.StartsWith("samples/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control (positive): each way of naming the library is reported, with its line.
	/// </summary>
	/// <param name="text">A line that names the library.</param>
	[Theory]
	[InlineData("<PackageVersion Include=\"" + UiLibraryRules.PACKAGE_ID + "\" Version=\"1.0.0\" />")]
	[InlineData("@using " + UiLibraryRules.PACKAGE_ID)]
	[InlineData("<link href=\"_content/" + UiLibraryRules.CLASS_PREFIX + "blazor/site.css\" />")]
	[InlineData("<" + UiLibraryRules.TYPE_PREFIX + "Button>Save</" + UiLibraryRules.TYPE_PREFIX + "Button>")]
	[InlineData("services.Add" + UiLibraryRules.TYPE_PREFIX + "Services();")]
	[InlineData("." + UiLibraryRules.CLASS_PREFIX + "-drawer a { color: inherit; }")]
	[InlineData("color: var(--" + UiLibraryRules.CLASS_PREFIX + "-palette-primary);")]
	public void Rule_ShouldReportEveryWayOfNamingTheLibrary(string text)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = UiLibraryRules.Scan("src/Sample.cs", "first line\r\n" + text);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.StartsWith("src/Sample.cs(2)", violation.ToString(), StringComparison.Ordinal);
	}

	/// <summary>
	/// Control (negative): words that only start like the prefix are not reported.
	/// </summary>
	/// <param name="text">A line that does not name the library.</param>
	[Theory]
	[InlineData("A " + UiLibraryRules.CLASS_PREFIX + "dy road.")]
	[InlineData(UiLibraryRules.TYPE_PREFIX + "dy")]
	[InlineData("class=\"hu" + UiLibraryRules.CLASS_PREFIX + "-less\"")]
	[InlineData("<PackageVersion Include=\"Lumeo\" Version=\"1.0.0\" />")]
	public void Rule_ShouldAcceptWordsThatOnlyLookAlike(string text)
		=> Assert.Empty(UiLibraryRules.Scan("src/Sample.cs", text));
}
