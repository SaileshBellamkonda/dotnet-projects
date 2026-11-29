// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the tracing rule of the Durable Task stack. See <see cref="DTFxTracingRules"/> for the rule and for how to extend
/// the scanned folders.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads code only: a mention in a comment, a documentation comment or a string is not a finding. The controls feed
/// samples to the same rule function, so a pattern that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class DTFxTracingScanTests
{
	/// <summary>
	/// The path that the samples of the controls claim to have; it lies in a scanned folder.
	/// </summary>
	private const string SAMPLE_PATH = "src/dtfx/Core/Sample.cs";

	/// <summary>
	/// Verifies that no file of the Durable Task projects or samples names the distributed-tracing setting.
	/// </summary>
	[Fact]
	public void DTFxSources_ShouldNotEnableDistributedTracing()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		List<CSharpSourceFile> files = LoadScannedFiles(root);

		// Act
		IReadOnlyList<SourceViolation> violations = DTFxTracingRules.Scan(files, DTFxTracingRules.ScannedPaths);

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Mentions of the Durable Task correlation settings (distributed tracing stays off)", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan sees the Durable Task sources, so that a moved folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void ScannedPaths_ShouldHoldDurableTaskSources()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> files = [.. LoadScannedFiles(root).Select(static file => file.RelativePath)];

		// Assert
		Assert.Contains(files, static path => path.StartsWith("src/dtfx/Core/", StringComparison.Ordinal));
		Assert.Contains(files, static path => path.StartsWith("src/nettiller/DTFx/", StringComparison.Ordinal));
		Assert.Contains(files, static path => path.StartsWith("src/servicenow/DTFx/", StringComparison.Ordinal));
		Assert.Contains(files, static path => path.StartsWith("samples/", StringComparison.Ordinal));
		Assert.True(files.Count >= 50, $"The scan found only {files.Count} files.");
	}

	/// <summary>
	/// Control: both constructs are found, with the file, the line and the pattern that matched.
	/// </summary>
	/// <param name="code">A line of code holding the construct.</param>
	/// <param name="pattern">The id of the pattern expected to match.</param>
	[Theory]
	[InlineData("CorrelationSettings.Current.EnableDistributedTracing = true;", "enable-distributed-tracing")]
	[InlineData("settings.EnableDistributedTracing = false;", "enable-distributed-tracing")]
	[InlineData("DurableTask.Core.Settings.CorrelationSettings settings = new();", "correlation-settings")]
	public void Rule_ShouldFlagEveryTracingConstruct(string code, string pattern)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, $"namespace GoldBull.DTFx.Core;\r\n\r\ninternal static class Sample\r\n{{\r\n\tprivate static void Run(dynamic settings)\r\n\t{{\r\n\t\t{code}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = DTFxTracingRules.Scan([file], DTFxTracingRules.ScannedPaths);

		// Assert
		Assert.Contains(violations, violation => violation.Rule.EndsWith(pattern, StringComparison.Ordinal) && violation.Line == 7);
		Assert.All(violations, static violation => Assert.Equal(SAMPLE_PATH, violation.File));
	}

	/// <summary>
	/// Control: the Durable Task layers of any pack of the two products that offer them are scanned, whatever the depth of the pack folder, so a new satellite needs no list edit; the other layers of the pack, a
	/// folder whose name only starts like the engine and the workflow layers are not.
	/// </summary>
	/// <param name="path">The repository-relative path that the sample claims to have.</param>
	/// <param name="scanned">Whether the rule scans the path.</param>
	[Theory]
	[InlineData("src/nettiller/Governance/DTFx/Activities/Sample.cs", true)]
	[InlineData("src/nettiller/Management/State/DTFx/Sample.cs", true)]
	[InlineData("src/nettiller/DTFx/Orchestrations/Sample.cs", true)]
	[InlineData("src/servicenow/Governance/DTFx/Sample.cs", true)]
	[InlineData("src/servicenow/DTFx/Sample.cs", true)]
	[InlineData("src/nettiller/Governance/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/Workflow/Steps/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/DTFxLike/Sample.cs", false)]
	[InlineData("src/nettiller/Governance/dtfx/Sample.cs", false)]
	[InlineData("src/opsrotaplus/Governance/DTFx/Sample.cs", false)]
	public void Rule_ShouldScanTheDurableTaskLayersOfAnyPack(string path, bool scanned)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(path, "namespace X;\r\ninternal static class S { static bool N() => settings.EnableDistributedTracing; }\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = DTFxTracingRules.Scan([file], DTFxTracingRules.ScannedPaths);

		// Assert
		Assert.Equal(scanned ? 1 : 0, violations.Count);
	}

	/// <summary>
	/// Control: mentions in comments and strings and files outside the scanned folders are not findings, and a folder added to
	/// the list is scanned.
	/// </summary>
	[Fact]
	public void Rule_ShouldAcceptCommentsAndScanOnlyTheListedFolders()
	{
		// Arrange
		const string CLEAN = """
			namespace X;

			internal static class Sample
			{
				// EnableDistributedTracing and CorrelationSettings appear only in this comment.
				private const string TEXT = "CorrelationSettings.Current.EnableDistributedTracing";
			}
			""";
		const string DIRTY = "namespace X;\r\ninternal static class S { static bool N() => settings.EnableDistributedTracing; }\r\n";
		CSharpSourceFile clean = CSharpSourceFile.Parse("src/dtfx/Core/Clean.cs", CLEAN);
		CSharpSourceFile outside = CSharpSourceFile.Parse("src/opsrotaplus/Outside.cs", DIRTY);
		CSharpSourceFile later = CSharpSourceFile.Parse("src/logmgmt/Later.cs", DIRTY);

		// Act
		IReadOnlyList<SourceViolation> forClean = DTFxTracingRules.Scan([clean, outside, later], DTFxTracingRules.ScannedPaths);
		IReadOnlyList<SourceViolation> forExtended = DTFxTracingRules.Scan([clean, outside, later], [.. DTFxTracingRules.ScannedPaths, "src/logmgmt"]);

		// Assert
		Assert.Empty(forClean);
		SourceViolation violation = Assert.Single(forExtended);
		Assert.Equal("src/logmgmt/Later.cs", violation.File);
	}

	/// <summary>
	/// Reads and parses every C# file of the scanned folders.
	/// </summary>
	/// <param name="root">The absolute path of the repository root.</param>
	/// <returns>The parsed files, each once, in path order per folder.</returns>
	private static List<CSharpSourceFile> LoadScannedFiles(string root) =>
	[
		.. BannedApiRules.EnumerateScanned(root, DTFxTracingRules.ScannedPaths)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];
}
