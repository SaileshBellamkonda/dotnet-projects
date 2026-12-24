// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the shape of the SSH test-case documents and the link between their cases and the tests, and proves against
/// invented documents and tests that each fault is reported.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class SshTestCaseRuleTests
{
	private const string FOLDER = SshTestCaseRules.CASE_FOLDER + "/";

	private const string TEST_PATH = "test/ssh/Protocol/PacketTests.cs";

	/// <summary>Verifies that the test-case documents and the SSH tests of the repository agree.</summary>
	[Fact]
	public void SshTestCases_ShouldBeWellFormedAndCovered()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<string> violations =
		[
			.. SshTestCaseRules.Find(
					[.. SshRepositoryFiles.Texts(repositoryRoot, SshTestCaseRules.CASE_FOLDER)],
					[.. SshRepositoryFiles.Sources(repositoryRoot, SshRepositoryFiles.TEST_FOLDER)],
					SshTestCaseRules.ScaffoldTestFiles)
				.Concat(SshTestCaseRules.FindScaffoldFaults(repositoryRoot, SshTestCaseRules.ScaffoldTestFiles))
				.Select(static violation => violation.ToString()),
		];

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Faults of the ssh test cases and tests", violations));
	}

	/// <summary>Verifies that a file name that is not a feature and five digits is reported.</summary>
	/// <param name="name">The file name.</param>
	[Theory]
	[InlineData("transport.md")]
	[InlineData("transport-1.md")]
	[InlineData("Transport-00001.md")]
	[InlineData("transport-00001.txt")]
	[InlineData("more/transport-00001.md")]
	public void Find_WithAWrongFileName_ShouldReportIt(string name)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([(FOLDER + name, Cases("TC-TRANSPORT-001"))], [], []);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies the limit of 500 lines.</summary>
	/// <param name="lines">The number of lines of the file.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(500, 0)]
	[InlineData(501, 1)]
	public void Find_WithALongFile_ShouldReportOnlyOneOverTheLimit(int lines, int expected)
	{
		// Arrange
		string text = Cases("TC-TRANSPORT-001") + string.Concat(Enumerable.Repeat("text\n", lines - 1));

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([Document("transport-00001.md", text)], [], []);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies that a case id used twice, in one file or two, is reported.</summary>
	[Fact]
	public void Find_WithARepeatedCaseId_ShouldReportIt()
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find(
			[Document("transport-00001.md", Cases("TC-TRANSPORT-001")), Document("transport-00002.md", Cases("TC-TRANSPORT-001", "TC-TRANSPORT-002"))],
			[],
			[]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(FOLDER + "transport-00002.md", violation.File);
	}

	/// <summary>Verifies that a malformed case heading and a file without any case are reported.</summary>
	/// <param name="text">The document.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("## TC-TRANSPORT-1 Short number\n## TC-TRANSPORT-002 Fine\n", 1)]
	[InlineData("## TC-transport-001 Lower case\n## TC-TRANSPORT-002 Fine\n", 1)]
	[InlineData("# Cases\n\nSee TC-TRANSPORT-001 elsewhere.\n", 1)]
	[InlineData("```\n## TC-TRANSPORT-001 An example\n```\n", 1)]
	public void Find_WithAWrongCaseHeading_ShouldReportIt(string text, int expected)
	{
		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([Document("transport-00001.md", text)], [], []);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies that a test that names no case, or one that no document has, is reported.</summary>
	/// <param name="attributes">The attributes of the test method.</param>
	[Theory]
	[InlineData("[Fact]")]
	[InlineData("[Theory]")]
	[InlineData("[DockerFact]")]
	[InlineData("[Fact, Trait(\"Category\", \"Pending\")]")]
	[InlineData("[Fact, Trait(\"Case\", \"TC-TRANSPORT-009\")]")]
	public void Find_WithATestThatNamesNoKnownCase_ShouldReportIt(string attributes)
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(TEST_PATH, $"class PacketTests {{ {attributes} public void Run() {{ }} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([], [test], []);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that a case without a test is reported once the tests of its area have begun.</summary>
	[Fact]
	public void Find_WithAnUntestedCaseOfATestedArea_ShouldReportIt()
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(TEST_PATH, "class PacketTests { [Fact][Trait(\"Case\", \"TC-TRANSPORT-001\")] public void Run() { } }");

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find(
			[Document("transport-00001.md", Cases("TC-TRANSPORT-001", "TC-TRANSPORT-002"))],
			[test],
			[]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Contains("TC-TRANSPORT-002", violation.Detail, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that an area whose tests have not begun may have untested cases, and that a case can be named on the
	/// method or on the class.
	/// </summary>
	[Fact]
	public void Find_WithCoveredAreasAndAnAreaStillInItsDocumentPhase_ShouldReportNothing()
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(
			TEST_PATH,
			"[Trait(\"Case\", \"TC-TRANSPORT-001\")] class PacketTests { [Theory] public void Run() { } " +
			"[Fact, Trait(\"Case\", \"TC-TRANSPORT-002\"), Trait(\"Category\", \"Pending\")] public void Other() { } public void Helper() { } }");

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find(
			[
				Document("transport-00001.md", Cases("TC-TRANSPORT-001", "TC-TRANSPORT-002")),
				Document("rekey-00001.md", Cases("TC-REKEY-001")),
			],
			[test],
			[]);

		// Assert
		Assert.Empty(violations);
	}

	/// <summary>Verifies that the tests of a listed scaffold file need no case, and that those of other files do.</summary>
	/// <param name="scaffold">The listed file.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(TEST_PATH, 0)]
	[InlineData("test/ssh/Protocol/OtherTests.cs", 1)]
	public void Find_WithAScaffoldFile_ShouldExemptOnlyItsTests(string scaffold, int expected)
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(TEST_PATH, "class PacketTests { [Fact] public void Run() { } }");

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([], [test], [scaffold]);

		// Assert
		Assert.Equal(expected, violations.Count);
	}

	/// <summary>Verifies that a scaffold entry exempts one test of its file, and that a test with a case does not use it up.</summary>
	[Fact]
	public void Find_WithASecondCaselessTestInAScaffoldFile_ShouldReportIt()
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(
			TEST_PATH,
			"class PacketTests\n{\n[Fact, Trait(\"Case\", \"TC-TRANSPORT-001\")] public void Named() { }\n[Fact] public void Run() { }\n[Fact] public void Other() { }\n}");

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([Document("transport-00001.md", Cases("TC-TRANSPORT-001"))], [test], [TEST_PATH]);

		// Assert
		SourceViolation violation = Assert.Single(violations);
		Assert.Equal(5, violation.Line);
	}

	/// <summary>
	/// Verifies that the tests of the interop folder need no case, that a folder that only looks like it gets nothing, and
	/// that a case named there must still exist.
	/// </summary>
	/// <param name="path">The file of the test.</param>
	/// <param name="attributes">The attributes of the test method.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("test/ssh/Interop/TransportTests.cs", "[Fact]", 0)]
	[InlineData("test/ssh/Interop/Peers/HelperTests.cs", "[Theory]", 0)]
	[InlineData("test/ssh/InteropLookalike/Tests.cs", "[Fact]", 1)]
	[InlineData("test/ssh/Protocol/Interop/Tests.cs", "[Fact]", 1)]
	[InlineData("test/ssh/Interop/TransportTests.cs", "[Fact, Trait(\"Case\", \"TC-TRANSPORT-009\")]", 1)]
	public void Find_InAFolderWithoutCases_ShouldAskForNone(string path, string attributes, int expected)
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(path, $"class Tests {{ {attributes} public void Run() {{ }} {attributes} public void Other() {{ }} }}");

		// Act
		IReadOnlyList<SourceViolation> violations = SshTestCaseRules.Find([], [test], []);

		// Assert
		Assert.Equal(expected * 2, violations.Count);
	}

	/// <summary>Verifies each condition of a scaffold entry: a full path of an SSH test file that exists and names no case.</summary>
	/// <param name="entry">The listed entry.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData("test/ssh/Protocol/ScaffoldTests.cs", 0)]
	[InlineData("test/ssh/Protocol/MissingTests.cs", 1)]
	[InlineData("test/ssh/Protocol/CaseTests.cs", 1)]
	[InlineData("ScaffoldTests.cs", 1)]
	[InlineData("Protocol/ScaffoldTests.cs", 1)]
	[InlineData("test/ssh/../ssh/Protocol/ScaffoldTests.cs", 1)]
	[InlineData("test\\ssh\\Protocol\\ScaffoldTests.cs", 1)]
	[InlineData("test/foundation/ScaffoldTests.cs", 1)]
	public void FindScaffoldFaults_ShouldAcceptOnlyAnExistingScaffoldFile(string entry, int expected)
	{
		// Arrange
		DirectoryInfo root = Directory.CreateTempSubdirectory("ssh-scaffold-");

		try
		{
			string folder = root.CreateSubdirectory("test/ssh/Protocol").FullName;
			File.WriteAllText(Path.Combine(folder, "ScaffoldTests.cs"), "class ScaffoldTests { [Fact] public void Run() { } }");
			File.WriteAllText(Path.Combine(folder, "CaseTests.cs"), "class CaseTests { [Fact, Trait(\"Case\", \"TC-TRANSPORT-001\")] public void Run() { } }");
			File.WriteAllText(Path.Combine(root.CreateSubdirectory("test/foundation").FullName, "ScaffoldTests.cs"), string.Empty);

			// Act
			IReadOnlyList<SourceViolation> violations = SshTestCaseRules.FindScaffoldFaults(root.FullName, [entry]);

			// Assert
			Assert.Equal(expected, violations.Count);
		}
		finally
		{
			root.Delete(recursive: true);
		}
	}

	private static (string Path, string Text) Document(string name, string text) => (FOLDER + name, text);

	private static string Cases(params IReadOnlyList<string> ids) => string.Concat(ids.Select(static id => $"## {id} A case\n"));
}
