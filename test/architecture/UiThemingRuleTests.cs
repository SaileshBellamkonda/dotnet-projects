// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Holds the component kit, the workflow screens and the approval inbox to <see cref="UiThemingRules"/>, and proves with
/// samples that the rule reports what it should and nothing else.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class UiThemingRuleTests
{
	private const string STYLE_SHEET = "src/foundation/Ui/wwwroot/ui.css";

	private const string LANE_COUNT_SOURCE = "src/foundation/Ui/UiChartLanes.cs";

	/// <summary>
	/// Verifies that no judged file names a colour or a font, or builds a theme.
	/// </summary>
	[Fact]
	public void JudgedProjects_ShouldTakeEveryColourAndFontFromTheTheme()
	{
		// Arrange
		ProjectReferenceGraph graph = ProjectReferenceGraph.Instance;

		// Act
		List<string> violations =
		[
			.. UiThemingRules.ScannedProjectFolders
				.SelectMany(folder => UiThemingRules.Enumerate(graph, folder))
				.Where(static path => !UiThemingRules.ThemeFiles.Contains(path, StringComparer.Ordinal))
				.SelectMany(path => UiThemingRules.Scan(path, RepositoryFiles.ReadText(graph.RepositoryRoot, path) ?? string.Empty))
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Colours, fonts or theme types in projects that take them from the theme", violations));
	}

	/// <summary>
	/// Verifies that the scan sees the components, the style sheet and the code of the kit and none of the projects nested
	/// in its folder, so that it cannot pass on an empty or a foreign set.
	/// </summary>
	[Fact]
	public void Scan_ShouldSeeTheKitAndNotTheProjectsNestedInIt()
	{
		// Act
		IReadOnlyList<string> files = UiThemingRules.Enumerate(ProjectReferenceGraph.Instance, "src/foundation/Ui");

		// Assert
		Assert.Contains(STYLE_SHEET, files);
		Assert.Contains("src/foundation/Ui/Components/ConfirmDialog.razor", files);
		Assert.Contains(LANE_COUNT_SOURCE, files);
		Assert.DoesNotContain(files, static path => path.StartsWith("src/foundation/Ui/Abstractions/", StringComparison.Ordinal));
		Assert.DoesNotContain(files, static path => path.StartsWith("src/foundation/Ui/Shell/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that the scan sees the style sheet and the components of the workflow screens and none of the project
	/// nested in their folder.
	/// </summary>
	[Fact]
	public void Scan_ShouldSeeTheWorkflowScreensAndNotTheProjectNestedInThem()
	{
		// Act
		IReadOnlyList<string> files = UiThemingRules.Enumerate(ProjectReferenceGraph.Instance, "src/workflow/Ui");

		// Assert
		Assert.Contains("src/workflow/Ui", UiThemingRules.ScannedProjectFolders);
		Assert.Contains("src/workflow/Ui/wwwroot/workflow-ui.css", files);
		Assert.Contains("src/workflow/Ui/Components/RunGraphCanvas.razor", files);
		Assert.Contains("src/workflow/Ui/Approvals", UiThemingRules.ScannedProjectFolders);
		Assert.Contains("src/workflow/Ui/Dashboards", UiThemingRules.ScannedProjectFolders);
		Assert.DoesNotContain(files, static path => path.StartsWith("src/workflow/Ui/Dashboards/", StringComparison.Ordinal));
		Assert.DoesNotContain(files, static path => path.StartsWith("src/workflow/Ui/Approvals/", StringComparison.Ordinal));
		Assert.Contains(
			"src/workflow/Ui/Approvals/Components/ApprovalInboxView.razor",
			UiThemingRules.Enumerate(ProjectReferenceGraph.Instance, "src/workflow/Ui/Approvals"));
	}

	/// <summary>
	/// Verifies that a third-party script in the vendor folder of the kit is not read, while the same file anywhere else
	/// still is.
	/// </summary>
	[Fact]
	public void Scan_ShouldSkipAVendoredScriptAndNotTheSameFileElsewhere()
	{
		// Arrange
		const string SAMPLE = "const background = \"#ff0000\";";

		// Act
		IReadOnlyList<SourceViolation> vendored = UiThemingRules.Scan(UiThemingRules.VendoredFolder + "echarts/echarts.min.js", SAMPLE);
		IReadOnlyList<SourceViolation> elsewhere = UiThemingRules.Scan("src/foundation/Ui/wwwroot/echarts.min.js", SAMPLE);

		// Assert
		Assert.Empty(vendored);
		Assert.NotEmpty(elsewhere);
	}

	/// <summary>
	/// Verifies that every exempt theme file is still there and still breaks the rule, so that the exemption goes when the
	/// theme does.
	/// </summary>
	[Fact]
	public void ThemeFiles_ShouldStillNeedTheirExemption()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> needless =
		[
			.. UiThemingRules.ThemeFiles.Where(path => !File.Exists(Path.Combine(root, path))
				|| UiThemingRules.Scan(path, RepositoryFiles.ReadText(root, path) ?? string.Empty).Count == 0),
		];

		// Assert
		Assert.True(needless.Count == 0, ViolationMessage.Describe("Exempt theme files that are gone or clean, to be removed from the exemption", needless));
	}

	/// <summary>
	/// Verifies that the rule, the lane count of the kit and its style sheet agree on the chart lanes.
	/// </summary>
	[Fact]
	public void ChartLanes_ShouldBeTheSameInTheRuleTheKitAndTheStyleSheet()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string count = RepositoryFiles.ReadText(root, LANE_COUNT_SOURCE)!;
		string styleSheet = RepositoryFiles.ReadText(root, STYLE_SHEET)!;

		// Act
		List<int> unstyled =
		[
			.. Enumerable.Range(0, UiThemingRules.ChartLanes)
				.Where(lane => !styleSheet.Contains(string.Create(CultureInfo.InvariantCulture, $"var(--ui-chart-lane-{lane}, "), StringComparison.Ordinal)),
		];

		// Assert
		Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"public static int Count => {UiThemingRules.ChartLanes};"), count, StringComparison.Ordinal);
		Assert.Empty(unstyled);
	}

	/// <summary>
	/// Control (positive) of the rule: each sample is reported.
	/// </summary>
	/// <param name="path">The path the sample claims to have.</param>
	/// <param name="sample">The text of the sample.</param>
	[Theory]
	[InlineData("a.css", "a { color: #fff; }")]
	[InlineData("a.css", "a { color: #1a63bd; }")]
	[InlineData("a.css", "a { background: rgb(0, 0, 0); }")]
	[InlineData("a.css", "a { box-shadow: 0 0 2px hsl(0 0% 0%); }")]
	[InlineData("a.css", "a { color: red; }")]
	[InlineData("a.css", "a { border: 1px solid black; }")]
	[InlineData("a.css", "a { font-family: Inter; }")]
	[InlineData("a.css", "a { font-family: ui-monospace, \"Fira Code\"; }")]
	[InlineData("a.css", "a { font: 12px Arial; }")]
	[InlineData("a.css", "@font-face { src: url(x); }")]
	[InlineData("a.css", "a { color: var(--ui-color-brand); }")]
	[InlineData("a.razor", "<Text Style=\"color:#d03b3b\">x</Text>")]
	[InlineData("a.razor", "<rect fill=\"white\" />")]
	[InlineData("a.razor", "<text font-family=\"Arial\">x</text>")]
	[InlineData("a.razor", "<ThemeBuilder />")]
	[InlineData("a.razor", "@inject IThemeService Theme")]
	[InlineData("a.razor", "@inject Lumeo.Services.IThemeService Theme")]
	[InlineData("a.razor", "<Icon Style=\"@($\"color:{Colors.Blue.Default}\")\" />")]
	[InlineData("a.cs", "class C { string Hex = \"#ABCDEF\"; }")]
	[InlineData("a.cs", "class C { IThemeService? Theme; }")]
	[InlineData("a.cs", "class C { object Service = new ThemeService(null!); }")]
	[InlineData("a.cs", "class C { object Light = System.Drawing.Color.FromArgb(0); }")]
	[InlineData("a.js", "themeManager.setScheme(\"blue\");")]
	[InlineData("a.js", "window.themeManager?.setMode(\"dark\");")]
	[InlineData("a.css", "a { background: rgb(var(--color-primary)); }")]
	[InlineData("a.js", "element.style.backgroundColor = \"tomato\";")]
	[InlineData("wwwroot/fonts/inter.woff2", "")]
	public void Rule_ShouldReport(string path, string sample)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = UiThemingRules.Scan(path, sample);

		// Assert
		Assert.NotEmpty(violations);
	}

	/// <summary>
	/// Control (negative) of the rule: fragment links, preprocessor directives, comments, the theme's own variables and
	/// the neutral keywords are not reported.
	/// </summary>
	/// <param name="path">The path the sample claims to have.</param>
	/// <param name="sample">The text of the sample.</param>
	[Theory]
	[InlineData("a.razor", "<a href=\"#add\">x</a>")]
	[InlineData("a.razor", "<Link Href=\"#bad\">x</Link>")]
	[InlineData("a.razor", "<path marker-end=\"url(#cab)\" />")]
	[InlineData("a.razor", "<span>&#8594; &#x29C9;</span>")]
	[InlineData("a.razor", "<Button Variant=\"Button.ButtonVariant.Destructive\">Delete</Button>")]
	[InlineData("a.razor", "<div Style=\"color: inherit\">The red one</div>")]
	[InlineData("a.razor", "@* a failed step is #d03b3b in the default theme *@")]
	[InlineData("a.cs", "#if DEBUG\nclass C { }\n#endif\n")]
	[InlineData("a.cs", "#region add\n#endregion\n")]
	[InlineData("a.cs", "// the default theme uses #4338ca\nclass C { }")]
	[InlineData("a.cs", "/// <summary>Red is #d03b3b.</summary>\nclass C { }")]
	[InlineData("a.cs", "class C { Color Tone = Color.Error; }")]
	[InlineData("a.cs", "class C { bool Has = registrations.IsService(typeof(IThemeService)); }")]
	[InlineData("a.cs", "class C { object Type = typeof(Lumeo.Services.IThemeService); }")]
	[InlineData("a.css", "a { color: currentColor; background: transparent; font: inherit; white-space: nowrap; }")]
	[InlineData("a.css", "a { font-family: var(--ui-font-mono, ui-monospace, monospace); }")]
	[InlineData("a.css", "a { border-color: var(--color-destructive); outline: 2px solid var(--color-ring); }")]
	[InlineData("a.css", "a { fill: color-mix(in srgb, var(--color-primary) 12%, transparent); }")]
	[InlineData("a.css", "a { background: rgb(from var(--color-primary) r g b / 10%); }")]
	[InlineData("a.css", "a { stroke: var(--ui-chart-lane-7, var(--color-muted-foreground)); }")]
	[InlineData("a.css", "a { font-family: var(--font-sans); border-radius: var(--radius-lg); }")]
	[InlineData("a.css", "/* white text on red */")]
	public void Rule_ShouldAccept(string path, string sample)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = UiThemingRules.Scan(path, sample);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Findings in a sample that follows the theme", [.. violations.Select(static violation => violation.ToString())]));
	}
}
