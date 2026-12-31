// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rules that tie the test-case documents of a product to its tests. <see cref="SshTestCaseRules"/> and
/// <see cref="LodeTestCaseRules"/> say which folder holds the documents and which tests need no case.
/// </summary>
/// <remarks>
/// <para>
/// A document is named <c>&lt;feature&gt;-&lt;5 digits&gt;.md</c>, sits in the case folder itself and has at most 500
/// lines. A case is a heading that starts with its id, <c>## TC-&lt;AREA&gt;-&lt;nnn&gt; title</c>; every file has one, and
/// no id has two.
/// </para>
/// <para>
/// A test names its cases with <c>[Trait("Case", "TC-AREA-001")]</c> on the method or on its class, with a literal id that
/// a document has. A case may lack a test while its area is in the document phase, that is, while no test names any case
/// of the area; from the first such test on, every case of the area needs one.
/// </para>
/// </remarks>
internal static partial class TestCaseRules
{
	private const string RULE = "test case";

	private const int LINE_LIMIT = 500;

	/// <summary>
	/// Finds the faults of the documents, of the tests, and of the link between them.
	/// </summary>
	/// <param name="caseFolder">The repository path of the folder of the test-case documents.</param>
	/// <param name="documents">The path and the text of each file of the test-case folder.</param>
	/// <param name="tests">The C# files of the tests.</param>
	/// <param name="exemptFolders">The folders whose tests need no case, as repository paths that end in a slash.</param>
	/// <param name="scaffolds">The paths of the test files of which one test needs no case.</param>
	/// <returns>The findings.</returns>
	public static IReadOnlyList<SourceViolation> Find(
		string caseFolder,
		IReadOnlyList<(string Path, string Text)> documents,
		IReadOnlyList<CSharpSourceFile> tests,
		IReadOnlyList<string> exemptFolders,
		IReadOnlyList<string> scaffolds)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(caseFolder);
		ArgumentNullException.ThrowIfNull(documents);
		ArgumentNullException.ThrowIfNull(tests);
		ArgumentNullException.ThrowIfNull(exemptFolders);
		ArgumentNullException.ThrowIfNull(scaffolds);

		List<SourceViolation> violations = [];
		Dictionary<string, (string File, int Line)> cases = new(StringComparer.Ordinal);

		foreach ((string path, string text) in documents)
		{
			ReadDocument(caseFolder, path, text, cases, violations);
		}

		HashSet<string> named = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile test in tests)
		{
			bool exemption = scaffolds.Contains(test.RelativePath, StringComparer.Ordinal);
			bool exemptFolder = exemptFolders.Any(folder => test.RelativePath.StartsWith(folder, StringComparison.Ordinal));

			foreach (MethodDeclarationSyntax method in test.Tree.GetRoot().DescendantNodes().OfType<MethodDeclarationSyntax>().Where(IsTest))
			{
				List<string> ids =
				[
					.. CasesOf(method.AttributeLists),
					.. method.Ancestors().OfType<TypeDeclarationSyntax>().SelectMany(static type => CasesOf(type.AttributeLists)),
				];

				if (ids.Count == 0 && exemption)
				{
					// The entry is spent on the first test without a case.
					exemption = false;
				}
				else if (ids.Count == 0 && !exemptFolder)
				{
					violations.Add(new SourceViolation(test.RelativePath, CSharpSourceFile.LineOf(method), RULE, $"the test {method.Identifier.Text} names no case"));
				}

				foreach (string id in ids)
				{
					if (!cases.ContainsKey(id))
					{
						violations.Add(new SourceViolation(test.RelativePath, CSharpSourceFile.LineOf(method), RULE, $"{method.Identifier.Text} names {id}, which no document has"));
					}

					named.Add(id);
				}
			}
		}

		HashSet<string> testedAreas = new(named.Select(AreaOf), StringComparer.Ordinal);

		violations.AddRange(cases
			.Where(entry => !named.Contains(entry.Key) && testedAreas.Contains(AreaOf(entry.Key)))
			.OrderBy(static entry => entry.Key, StringComparer.Ordinal)
			.Select(static entry => new SourceViolation(entry.Value.File, entry.Value.Line, RULE, $"{entry.Key} has no test, and the tests of its area have begun")));

		return violations;
	}

	/// <summary>
	/// Checks one document and collects its cases.
	/// </summary>
	private static void ReadDocument(string caseFolder, string path, string text, Dictionary<string, (string File, int Line)> cases, List<SourceViolation> violations)
	{
		if (!path.StartsWith(caseFolder + "/", StringComparison.Ordinal) || !FileNamePattern().IsMatch(path[(caseFolder.Length + 1)..]))
		{
			violations.Add(new SourceViolation(path, 0, RULE, "a test-case file is named <feature>-<5 digits>.md and sits in the folder itself"));
			return;
		}

		string[] lines = text.ReplaceLineEndings("\n").TrimEnd('\n').Split('\n');

		if (lines.Length > LINE_LIMIT)
		{
			violations.Add(new SourceViolation(path, LINE_LIMIT + 1, RULE, $"the file has {lines.Length} lines; the limit is {LINE_LIMIT}"));
		}

		bool fenced = false;
		bool anyCase = false;

		for (int index = 0; index < lines.Length; index++)
		{
			if (lines[index].StartsWith("```", StringComparison.Ordinal) || lines[index].StartsWith("~~~", StringComparison.Ordinal))
			{
				fenced = !fenced;
				continue;
			}

			Match heading = CaseHeadingPattern().Match(lines[index]);

			if (fenced || !heading.Success)
			{
				continue;
			}

			string id = heading.Groups["id"].Value;

			if (!CaseIdPattern().IsMatch(id))
			{
				violations.Add(new SourceViolation(path, index + 1, RULE, $"'{id}' is not an id of the form TC-<AREA>-<nnn>"));
				continue;
			}

			anyCase = true;

			if (!cases.TryAdd(id, (path, index + 1)))
			{
				violations.Add(new SourceViolation(path, index + 1, RULE, $"{id} is already used in {cases[id].File}"));
			}
		}

		if (!anyCase)
		{
			violations.Add(new SourceViolation(path, 0, RULE, "the file has no case heading"));
		}
	}

	private static bool IsTest(MethodDeclarationSyntax method) =>
		method.AttributeLists
			.SelectMany(static list => list.Attributes)
			.Select(static attribute => SimpleName(attribute))
			.Any(static name => name.EndsWith("Fact", StringComparison.Ordinal) || name.EndsWith("Theory", StringComparison.Ordinal));

	private static IEnumerable<string> CasesOf(IEnumerable<AttributeListSyntax> lists)
	{
		foreach (AttributeSyntax attribute in lists.SelectMany(static list => list.Attributes))
		{
			if (SimpleName(attribute) == "Trait"
				&& attribute.ArgumentList is { Arguments: { Count: 2 } arguments }
				&& Literal(arguments[0]) == "Case"
				&& Literal(arguments[1]) is string id)
			{
				yield return id;
			}
		}
	}

	private static string SimpleName(AttributeSyntax attribute)
	{
		string name = attribute.Name.ToString().Split('.', ':')[^1];

		return name.EndsWith("Attribute", StringComparison.Ordinal) ? name[..^"Attribute".Length] : name;
	}

	private static string? Literal(AttributeArgumentSyntax argument) =>
		argument.Expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression)
			? literal.Token.ValueText
			: null;

	private static string AreaOf(string id) => id[..Math.Max(0, id.LastIndexOf('-'))];

	[GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*-\d{5}\.md$", RegexOptions.CultureInvariant)]
	private static partial Regex FileNamePattern();

	[GeneratedRegex(@"^#{1,6}[ \t]+(?<id>TC-[^\s:]+)", RegexOptions.CultureInvariant)]
	private static partial Regex CaseHeadingPattern();

	[GeneratedRegex(@"^TC-[A-Z][A-Z0-9]*-\d{3}$", RegexOptions.CultureInvariant)]
	private static partial Regex CaseIdPattern();
}
