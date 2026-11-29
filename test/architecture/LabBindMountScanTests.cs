// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the "no bind mounts" rule of the live tier: a lab that NetTiller code or a NetTiller test deploys has no bind mount of
/// its own. See <see cref="LabBindMountRules"/> for the banned members, the scope and the reason.
/// </summary>
/// <remarks>
/// <para>
/// The scan reads the identifiers of C# code only. The controls below feed samples to the same rule function, and one of them
/// adds a bind to the text of a real lab fixture, so a rule that stopped matching turns the suite red.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LabBindMountScanTests
{
	/// <summary>
	/// The path that the samples of the controls claim to have; it lies in the scope of the rule.
	/// </summary>
	private const string SAMPLE_PATH = "test/nettiller/Integration/Standalone/Live/Sample.cs";

	/// <summary>
	/// The path of a real lab fixture that the mutation control changes in memory.
	/// </summary>
	private const string LAB_FIXTURE_PATH = "test/nettiller/TestKit/Fixtures/SshLab.cs";

	/// <summary>
	/// Verifies that no C# file of the NetTiller sources and of the NetTiller tests adds a bind mount to a lab.
	/// </summary>
	[Fact]
	public void NetTillerCodeAndTests_ShouldAddNoBindMountToALab()
	{
		// Arrange
		List<CSharpSourceFile> files = LoadScope(ProjectReferenceGraph.Instance.RepositoryRoot);

		// Act
		List<SourceViolation> violations = [.. files.SelectMany(LabBindMountRules.ScanSource)];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Bind mounts in the live tier of NetTiller", [.. violations.Select(static violation => violation.ToString())]));
	}

	/// <summary>
	/// Verifies that the scan sees the NetTiller sources and tests, the lab fixtures among them, and nothing of the library that
	/// owns its mounts, so that a moved folder cannot make the rule pass on an empty set.
	/// </summary>
	[Fact]
	public void Scope_ShouldHoldTheNetTillerSourcesAndTheirTests_AndNotTheLibraryItself()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		HashSet<string> paths = [.. LoadScope(root).Select(static file => file.RelativePath)];

		// Assert
		Assert.True(paths.Count > 500, $"The scan found only {paths.Count} source files.");
		Assert.Contains("src/nettiller/Core/NetTillerClient.cs", paths);
		Assert.Contains(paths, static path => path.StartsWith("src/nettiller/ContainerLab/", StringComparison.Ordinal));
		Assert.Contains("test/nettiller/Core/NetTillerClientTests.cs", paths);
		Assert.Contains(LAB_FIXTURE_PATH, paths);
		Assert.Contains(paths, static path => path.StartsWith("test/nettiller/Integration/DTFx/ContainerLab/", StringComparison.Ordinal));
		Assert.Contains(paths, static path => path.StartsWith("test/nettiller/Integration/Workflow/ContainerLab/", StringComparison.Ordinal));
		Assert.Contains(paths, static path => path.StartsWith("test/nettiller/Integration/Standalone/Live/", StringComparison.Ordinal));
		Assert.DoesNotContain(paths, static path => path.StartsWith("src/foundation/ContainerLab/", StringComparison.Ordinal) || path.StartsWith("test/foundation/ContainerLab/", StringComparison.Ordinal));
		Assert.DoesNotContain(paths, static path => path.Contains("/obj/", StringComparison.Ordinal) || path.Contains("/bin/", StringComparison.Ordinal));
	}

	/// <summary>
	/// Control: every member that adds a bind is found, with the file and the line, in the shapes in which a lab setup would use it.
	/// </summary>
	/// <param name="code">A line of code holding the member.</param>
	[Theory]
	[InlineData("options.ExtraBindMounts.Add(\"/host:/container\");")]
	[InlineData("object container = builder.WithBindMount(\"/host\", \"/container\");")]
	[InlineData("object container = builder.WithVolumeMount(\"volume\", \"/container\");")]
	[InlineData("object container = builder.WithMount(mount);")]
	[InlineData("object container = builder.WithTmpfsMount(\"/container\");")]
	[InlineData("parameters.HostConfig.Binds = [\"/host:/container\"];")]
	[InlineData("lab.BindMounts = [];")]
	public void Rule_ShouldFlagEveryMemberThatAddsABind(string code)
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(SAMPLE_PATH, $"namespace GoldBull.Sample;\r\n\r\ninternal static class Sample\r\n{{\r\n\tprivate static void Run(dynamic options, dynamic builder, dynamic parameters, dynamic lab, dynamic mount)\r\n\t{{\r\n\t\t{code}\r\n\t}}\r\n}}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = LabBindMountRules.ScanSource(file);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(7, violation.Line);
		Assert.Equal(LabBindMountRules.RULE, violation.Rule);
		Assert.Equal(SAMPLE_PATH, violation.File);
	}

	/// <summary>
	/// Control: prose is not code. The names in a comment, a documentation comment and a string literal, and a longer identifier
	/// that merely contains one, are left alone.
	/// </summary>
	[Fact]
	public void Rule_ShouldIgnoreProseAndLongerIdentifiers()
	{
		// Arrange
		CSharpSourceFile file = CSharpSourceFile.Parse(
			SAMPLE_PATH,
			"namespace GoldBull.Sample;\r\n\r\n/// <summary>No ExtraBindMounts and no WithBindMount here.</summary>\r\ninternal static class Sample\r\n{\r\n\t// options.ExtraBindMounts.Add(\"/a:/b\");\r\n\tprivate const string TEXT = \"builder.WithBindMount\";\r\n\r\n\tprivate static int NoExtraBindMountsHere() => TEXT.Length;\r\n}\r\n");

		// Act
		IReadOnlyList<SourceViolation> violations = LabBindMountRules.ScanSource(file);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>
	/// Control: adding a bind to a file of the real scope is found. The text of a lab fixture gets one member that fills the
	/// options of the helper container, and the scan names that line; the unchanged fixture is accepted.
	/// </summary>
	[Fact]
	public void Rule_ShouldFlagABindAddedToARealLabFixture()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		string text = RepositoryFiles.ReadText(root, LAB_FIXTURE_PATH) ?? string.Empty;
		string mutatedText = text + "\r\ninternal static class BindMutation\r\n{\r\n\tprivate static void Run(dynamic options) => options.ExtraBindMounts.Add(\"/host:/container\");\r\n}\r\n";
		CSharpSourceFile mutated = CSharpSourceFile.Parse(LAB_FIXTURE_PATH, mutatedText);

		// Act
		IReadOnlyList<SourceViolation> violations = LabBindMountRules.ScanSource(mutated);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(mutatedText.Split('\n').Length - 2, violation.Line);
		Assert.Empty(LabBindMountRules.ScanSource(CSharpSourceFile.Parse(LAB_FIXTURE_PATH, text)));
	}

	/// <summary>
	/// Reads and parses every C# file of the folders in the scope of the rule.
	/// </summary>
	/// <param name="root">The absolute path of the repository root.</param>
	/// <returns>The parsed files.</returns>
	private static List<CSharpSourceFile> LoadScope(string root) =>
	[
		.. LabBindMountRules.Scope
			.SelectMany(folder => RepositoryFiles.Enumerate(root, folder))
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];
}
