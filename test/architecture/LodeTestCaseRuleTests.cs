// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// Enforces the shape of the Lode test-case documents and the link between their cases and the tests.
/// </summary>
/// <remarks>
/// <para>
/// The faults the shared rule reports are proven in <see cref="SshTestCaseRuleTests"/>; the tests here prove what differs
/// for Lode.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class LodeTestCaseRuleTests
{
	private const string DOCUMENT_PATH = LodeTestCaseRules.CASE_FOLDER + "/lexical-00001.md";

	/// <summary>Verifies that the test-case documents and the Lode tests of the repository agree.</summary>
	[Fact]
	public void LodeTestCases_ShouldBeWellFormedAndCovered()
	{
		// Arrange
		string repositoryRoot = ProjectReferenceGraph.Instance.RepositoryRoot;

		// Act
		List<(string Path, string Text)> documents = [.. SshRepositoryFiles.Texts(repositoryRoot, LodeTestCaseRules.CASE_FOLDER)];
		List<CSharpSourceFile> tests = [.. SshRepositoryFiles.Sources(repositoryRoot, LodeTestCaseRules.TEST_FOLDER)];
		List<string> violations = [.. LodeTestCaseRules.Find(documents, tests).Select(static violation => violation.ToString())];

		// Assert
		Assert.NotEmpty(documents);
		Assert.NotEmpty(tests);
		Assert.True(violations.Count == 0, ViolationMessage.Describe("Faults of the Lode test cases and tests", violations));
	}

	/// <summary>Verifies that no Lode test folder is exempt and that there is no scaffold file.</summary>
	/// <param name="path">The file of the test.</param>
	[Theory]
	[InlineData("test/foundation/Lode/ScaffoldTests.cs")]
	[InlineData("test/foundation/Lode/Interop/JsonTests.cs")]
	[InlineData("test/foundation/Lode/Fuzz/ReaderTests.cs")]
	public void Find_WithATestThatNamesNoCase_ShouldReportItWhereverItIs(string path)
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse(path, "class Tests { [Fact] public void Run() { } }");

		// Act
		IReadOnlyList<SourceViolation> violations = LodeTestCaseRules.Find([], [test]);

		// Assert
		Assert.Single(violations);
	}

	/// <summary>Verifies that the documents are read from the Lode folder, and that a case a test names counts.</summary>
	/// <param name="document">The path of the document.</param>
	/// <param name="expected">The number of findings.</param>
	[Theory]
	[InlineData(DOCUMENT_PATH, 0)]
	[InlineData(LodeTestCaseRules.CASE_FOLDER + "-old/lexical-00001.md", 2)]
	public void Find_WithACaseOfADocument_ShouldAcceptOnlyTheLodeFolder(string document, int expected)
	{
		// Arrange
		CSharpSourceFile test = CSharpSourceFile.Parse("test/foundation/Lode/ReaderTests.cs", "class Tests { [Fact, Trait(\"Case\", \"TC-LEX-001\")] public void Run() { } }");

		// Act
		IReadOnlyList<SourceViolation> violations = LodeTestCaseRules.Find([(document, "## TC-LEX-001 A case\n")], [test]);

		// Assert
		Assert.Equal(expected, violations.Count);
	}
}
