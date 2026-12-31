// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Architecture;

/// <summary>
/// The rules that tie the Lode test-case documents to the Lode tests, on top of <see cref="TestCaseRules"/>.
/// </summary>
/// <remarks>
/// <para>
/// Every Lode test names a case: no folder is exempt and there are no scaffold files.
/// </para>
/// </remarks>
internal static class LodeTestCaseRules
{
	/// <summary>The folder of the test-case documents.</summary>
	public const string CASE_FOLDER = "docs/dev/lode/test-cases";

	/// <summary>The folder of the tests of the Lode projects.</summary>
	public const string TEST_FOLDER = "test/foundation/Lode";

	/// <summary>
	/// Finds the faults of the documents, of the tests, and of the link between them.
	/// </summary>
	/// <param name="documents">The path and the text of each file of the test-case folder.</param>
	/// <param name="tests">The C# files of the Lode tests.</param>
	/// <returns>The findings.</returns>
	public static IReadOnlyList<SourceViolation> Find(IReadOnlyList<(string Path, string Text)> documents, IReadOnlyList<CSharpSourceFile> tests) =>
		TestCaseRules.Find(CASE_FOLDER, documents, tests, exemptFolders: [], scaffolds: []);
}
