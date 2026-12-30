// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The rules that tie the SSH test-case documents to the SSH tests.
/// </summary>
/// <remarks>
/// <para>
/// A file of <c>docs/dev/ssh/test-cases/</c> is named <c>&lt;feature&gt;-&lt;5 digits&gt;.md</c> and has at most 500
/// lines. A case is a heading that starts with its id, <c>## TC-&lt;AREA&gt;-&lt;nnn&gt; title</c>; every file has one, and
/// no id has two.
/// </para>
/// <para>
/// A test names its cases with <c>[Trait("Case", "TC-AREA-001")]</c> on the method or on its class, with a literal id that
/// a document has. A case may lack a test while its area is in the document phase, that is, while no test names any case
/// of the area; from the first such test on, every case of the area needs one.
/// </para>
/// <para>
/// A new test project needs a test before any case exists. Its file is listed in <see cref="ScaffoldTestFiles"/> with the
/// full repository path, and one test of it needs no case. A listed file exists and names no case.
/// </para>
/// <para>
/// The tests under a folder of <see cref="ExemptFolders"/> need no case. A case one of them does name must still exist.
/// </para>
/// </remarks>
internal static partial class SshTestCaseRules
{
	/// <summary>The folder of the test-case documents.</summary>
	public const string CASE_FOLDER = "docs/dev/ssh/test-cases";

	private const string RULE = "test case";

	private const int LINE_LIMIT = 500;

	/// <summary>
	/// The folders whose tests need no case, as repository paths that end in a slash.
	/// </summary>
	public static readonly ImmutableArray<string> ExemptFolders =
	[
		// Black-box tests against OpenSSH in a container. Each says in its comments what it proves, and no test-case
		// documents are written for them, so there is no case to name.
		SshRepositoryFiles.TEST_FOLDER + "/Interop/",

		// Seeded mutation of the input of every parser. Each class says in its comments which input it mutates, and no
		// test-case documents are written for them.
		SshRepositoryFiles.TEST_FOLDER + "/Fuzz/",

		// The tests of the BouncyCastle package, written after test-case documents stopped being written. Each class says
		// in its comments what it proves and where its expectations come from.
		SshRepositoryFiles.TEST_FOLDER + "/Algorithms/BouncyCastle/",
	];

	/// <summary>
	/// The test files of which one test needs no case: full repository paths, for example of the first test of a new test
	/// project. Remove an entry when its file is replaced by tests of cases.
	/// </summary>
	public static readonly ImmutableArray<string> ScaffoldTestFiles =
	[
		"test/ssh/Abstractions/ScaffoldTests.cs",
		"test/ssh/Agent/ScaffoldTests.cs",
		"test/ssh/Authentication/Gssapi/ScaffoldTests.cs",
		"test/ssh/Certificates/X509/ScaffoldTests.cs",
		"test/ssh/PublicKeys/ScaffoldTests.cs",
		"test/ssh/HostKeys/Dns/ScaffoldTests.cs",
		"test/ssh/Signers/CertificateStore/ScaffoldTests.cs",
		"test/ssh/Signers/Pkcs11/ScaffoldTests.cs",
		"test/ssh/Algorithms/Legacy/ScaffoldTests.cs",
		"test/ssh/Profiles/Cnsa/ScaffoldTests.cs",
		"test/ssh/Testing/ScaffoldTests.cs",
		"test/ssh/Audit/ScaffoldTests.cs",
		"test/ssh/Audit/Syslog/ScaffoldTests.cs",
		"test/ssh/Server/Policy/ScaffoldTests.cs",
		"test/ssh/Server/Admin/ScaffoldTests.cs",
		"test/ssh/Server/Terminal/ScaffoldTests.cs",
		"test/ssh/Broker/ScaffoldTests.cs",
		"test/ssh/Resume/ScaffoldTests.cs",
		"test/ssh/Automation/ScaffoldTests.cs",
		"test/ssh/Certificates/ScaffoldTests.cs",
		"test/ssh/Signatures/ScaffoldTests.cs",
		"test/ssh/HostKeys/Rotation/ScaffoldTests.cs",
		"test/ssh/Authentication/Kem/ScaffoldTests.cs",
		"test/ssh/Algorithms/Experimental/ScaffoldTests.cs",
		"test/ssh/Extensions/Experimental/ScaffoldTests.cs",
		"test/ssh/Tunnels/Tcp/ScaffoldTests.cs",
		"test/ssh/Tunnels/Socks5/ScaffoldTests.cs",
		"test/ssh/Tunnels/HttpConnect/ScaffoldTests.cs",
		"test/ssh/Tunnels/X11/ScaffoldTests.cs",
		"test/ssh/Carriers/Proxy/ScaffoldTests.cs",
		"test/ssh/Carriers/Tls/ScaffoldTests.cs",
		"test/ssh/Carriers/WebSocket/ScaffoldTests.cs",
		"test/ssh/Carriers/ProxyProtocol/ScaffoldTests.cs",
		"test/ssh/Carriers/CallHome/ScaffoldTests.cs",
		"test/ssh/Sftp/Protocol/ScaffoldTests.cs",
		"test/ssh/Sftp/Client/ScaffoldTests.cs",
		"test/ssh/Sftp/Server/ScaffoldTests.cs",
		"test/ssh/Client/ScaffoldTests.cs",
		"test/ssh/Server/ScaffoldTests.cs",
	];

	/// <summary>
	/// Finds the faults of the documents, of the tests, and of the link between them.
	/// </summary>
	/// <param name="documents">The path and the text of each file of the test-case folder.</param>
	/// <param name="tests">The C# files of the SSH tests.</param>
	/// <param name="scaffolds">The paths of the test files of which one test needs no case.</param>
	/// <returns>The findings.</returns>
	public static IReadOnlyList<SourceViolation> Find(IReadOnlyList<(string Path, string Text)> documents, IReadOnlyList<CSharpSourceFile> tests, IReadOnlyList<string> scaffolds)
	{
		ArgumentNullException.ThrowIfNull(documents);
		ArgumentNullException.ThrowIfNull(tests);
		ArgumentNullException.ThrowIfNull(scaffolds);

		List<SourceViolation> violations = [];
		Dictionary<string, (string File, int Line)> cases = new(StringComparer.Ordinal);

		foreach ((string path, string text) in documents)
		{
			ReadDocument(path, text, cases, violations);
		}

		HashSet<string> named = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile test in tests)
		{
			bool exemption = scaffolds.Contains(test.RelativePath, StringComparer.Ordinal);
			bool exemptFolder = ExemptFolders.Any(folder => test.RelativePath.StartsWith(folder, StringComparison.Ordinal));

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
	/// Finds the entries of the scaffold list that are not a full repository path of an existing SSH test file without a
	/// case. The disk is read, so a file counts before it is committed.
	/// </summary>
	/// <param name="repositoryRoot">The absolute path of the repository root.</param>
	/// <param name="scaffolds">The listed paths.</param>
	/// <returns>One finding per wrong entry.</returns>
	public static IReadOnlyList<SourceViolation> FindScaffoldFaults(string repositoryRoot, IReadOnlyList<string> scaffolds)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
		ArgumentNullException.ThrowIfNull(scaffolds);

		List<SourceViolation> violations = [];

		foreach (string entry in scaffolds)
		{
			string path = Path.Combine(repositoryRoot, entry);
			string? fault = !ScaffoldPathPattern().IsMatch(entry) ? $"is not the full repository path of a C# file under {SshRepositoryFiles.TEST_FOLDER}/"
				: !File.Exists(path) ? "does not exist"
				: CaseMentionPattern().IsMatch(File.ReadAllText(path)) ? "names a case, so it is not a scaffold file"
				: null;

			if (fault is not null)
			{
				violations.Add(new SourceViolation(entry, 0, RULE, $"the scaffold entry {fault}"));
			}
		}

		return violations;
	}

	/// <summary>
	/// Checks one document and collects its cases.
	/// </summary>
	private static void ReadDocument(string path, string text, Dictionary<string, (string File, int Line)> cases, List<SourceViolation> violations)
	{
		if (!path.StartsWith(CASE_FOLDER + "/", StringComparison.Ordinal) || !FileNamePattern().IsMatch(path[(CASE_FOLDER.Length + 1)..]))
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

	private static IEnumerable<string> CasesOf(IEnumerable<AttributeListSyntax> lists) =>
		lists
			.SelectMany(static list => list.Attributes)
			.Where(static attribute => SimpleName(attribute) == "Trait" && attribute.ArgumentList?.Arguments.Count == 2)
			.Select(static attribute => (Name: Literal(attribute.ArgumentList!.Arguments[0]), Value: Literal(attribute.ArgumentList.Arguments[1])))
			.Where(static trait => trait.Name == "Case" && trait.Value is not null)
			.Select(static trait => trait.Value!);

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

	[GeneratedRegex(@"^test/ssh/(?:(?!\.\./)[^/\\]+/)*[^/\\]+\.cs$", RegexOptions.CultureInvariant)]
	private static partial Regex ScaffoldPathPattern();

	[GeneratedRegex(@"\bTC-[A-Z0-9]+-\d", RegexOptions.CultureInvariant)]
	private static partial Regex CaseMentionPattern();

	[GeneratedRegex(@"^[a-z0-9]+(?:-[a-z0-9]+)*-\d{5}\.md$", RegexOptions.CultureInvariant)]
	private static partial Regex FileNamePattern();

	[GeneratedRegex(@"^#{1,6}[ \t]+(?<id>TC-[^\s:]+)", RegexOptions.CultureInvariant)]
	private static partial Regex CaseHeadingPattern();

	[GeneratedRegex(@"^TC-[A-Z][A-Z0-9]*-\d{3}$", RegexOptions.CultureInvariant)]
	private static partial Regex CaseIdPattern();
}
