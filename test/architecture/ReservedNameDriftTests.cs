// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

/// <summary>
/// The drift test of the reserved first segments: every name that first-party code gives to a step, an activity, a workflow or an orchestration starts with a first segment that the core name policy reserves, or is on a short list of names that
/// existed before the policy.
/// </summary>
/// <remarks>
/// <para>
/// A package that contributes work to an engine may not use a first segment that first-party work uses, and the core refuses such a name when the package registers it. That refusal only protects the words that the table of the core holds, so a
/// first-party name under a word that is not in the table would be open to a package that takes the word as its pack. The scan reads every <c>[Step]</c>, <c>[Activity]</c>, <c>[Workflow]</c> and <c>[Orchestration]</c> below <c>src</c> from the
/// sources (no build output): the name is a string literal, a constant that is written out (<c>Constants.NAME</c> or a bare <c>NAME</c>, resolved by its simple name over every constant of the sources), or the first argument of the attribute. A
/// name that cannot be resolved, or whose constant has two different values, is a finding and never a skip.
/// </para>
/// <para>
/// The core table holds eight words. Two more that first-party work uses, <c>Ssh</c> and <c>Sftp</c>, are not in it because the vocabulary rule of the core forbids them as words in the core sources; this file holds them instead, outside that scan,
/// and a first-party name under one of them is accepted only when it is listed, by kind and exact name. The list also holds the bare names that no pack leads (the HTTP steps and activities, the clean-up workflow and orchestration). The list must
/// shrink: an entry that no source declares any more is a finding, and so is an entry that a reserved word already covers.
/// </para>
/// <para>
/// The words of the core are written out here as fixed literals, and a second test reads the table from the source of the core and compares it with them, so a word that is added to or dropped from the table fails a test until this file is changed with it.
/// The architecture project takes no project reference, so the table is read as text.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public class ReservedNameDriftTests
{
	private const string SCAN_ROOT = "src";

	private const string CORE_TABLE_FILE = "src/nettiller/Core/Features/ContributedNames.cs";

	private const string CORE_TABLE_FIELD = "_reservedWords";

	private const string ATTRIBUTE_SUFFIX = "Attribute";

	private const string NAME_ARGUMENT = "Name";

	private const char SEPARATOR = '/';

	private static readonly FrozenSet<string> _kinds = FrozenSet.Create(StringComparer.Ordinal, "Step", "Activity", "Workflow", "Orchestration");

	// The reserved first segments that the table of the core holds, compared without regard to case as the core does.
	private static readonly string[] _coreWords = ["NetTiller", "ITSM", "ServiceNow", "Workflow", "Orchestration", "Database", "Email", "DTFx"];

	// The reserved first segments that the core cannot hold, because its vocabulary rule forbids them as words.
	private static readonly string[] _unenforcedWords = ["Ssh", "Sftp"];

	// The names that exist before the policy: five steps and five activities under the two words the core cannot enforce, then the bare names that no pack leads.
	private static readonly (string Kind, string Name)[] _grandfathered =
	[
		("Step", "Ssh/ExecuteCommand"),
		("Step", "Ssh/ExecuteScript"),
		("Step", "Ssh/TestConnection"),
		("Step", "Sftp/Upload"),
		("Step", "Sftp/Download"),
		("Activity", "Ssh/ExecuteCommand"),
		("Activity", "Ssh/ExecuteScript"),
		("Activity", "Ssh/TestConnection"),
		("Activity", "Sftp/Upload"),
		("Activity", "Sftp/Download"),
		("Step", "JsonHttpGet"),
		("Step", "JsonHttpPost"),
		("Step", "JsonHttpPut"),
		("Step", "JsonHttpPatch"),
		("Step", "JsonHttpDelete"),
		("Activity", "JsonHttpGet"),
		("Activity", "JsonHttpPost"),
		("Activity", "JsonHttpPut"),
		("Activity", "JsonHttpPatch"),
		("Activity", "JsonHttpDelete"),
		("Workflow", "CleanupWorkflow"),
		("Orchestration", "CleanupOrchestration"),
	];

	// The parsed sources of the real tree and the names found in them, built once for every test that walks the tree. The probe tests never read them: each hands its own in-memory sources to the scan, so a probe always runs the code under test.
	private static readonly Lazy<IReadOnlyList<CSharpSourceFile>> _realSources = new(static () => LoadSources(ProjectReferenceGraph.Instance.RepositoryRoot));

	private static readonly Lazy<IReadOnlyList<DeclaredName>> _realNames = new(static () => Collect(_realSources.Value));

	/// <summary>One attribute of a first-party declaration: its kind, the name it declares (<see langword="null"/> when the name cannot be resolved), where it is, and why it cannot be resolved.</summary>
	private readonly record struct DeclaredName(string Kind, string? Name, string File, int Line, string? Problem);

	/// <summary>The words of the table of reserved first segments in the source of the core, and a problem for each element of the table that could not be read.</summary>
	private sealed record ReservedTable(List<string> Words, List<string> Problems);

	/// <summary>
	/// Verifies that every name that first-party code declares for a step, an activity, a workflow or an orchestration starts with a word that the core reserves, or is grandfathered by kind and exact name.
	/// </summary>
	[Fact]
	public void FirstPartyNames_ShouldStartWithAReservedWordOrBeGrandfathered()
	{
		// Arrange
		IReadOnlyList<DeclaredName> names = _realNames.Value;

		// Act
		List<string> violations = Check(names, WordSet(_coreWords), WordSet(_unenforcedWords), _grandfathered.ToFrozenSet());

		// Assert
		Assert.True(violations.Count == 0, ViolationMessage.Describe("First-party names whose first segment is not reserved and that are not grandfathered", violations));
	}

	/// <summary>
	/// Verifies that the scan finds names through each way a name is written, so that a scan that stopped resolving constants, or stopped reading an attribute, cannot pass on an empty or partial walk.
	/// </summary>
	[Fact]
	public void FirstPartyNameScan_ShouldFindTheKnownNamesThroughEveryWayAttributesWriteThem()
	{
		// Arrange
		IReadOnlyList<DeclaredName> names = _realNames.Value;

		// The floors are fixed literals of this test, a few below what the sources held when they were set (38 steps, 38 activities, 11 workflows, 11 orchestrations): a scan that silently drops a whole kind, or most of the names of one, falls below
		// a floor, and a small legitimate removal does not.
		(string Kind, int AtLeast)[] floors = [("Step", 33), ("Activity", 33), ("Workflow", 8), ("Orchestration", 8)];
		(string Kind, string Name)[] known =
		[
			("Step", "NetTiller/Command/Send"),
			("Activity", "NetTiller/Command/Send"),
			("Workflow", "NetTiller/Port/Down"),
			("Orchestration", "NetTiller/Port/Down"),
			("Workflow", "CleanupWorkflow"),
			("Orchestration", "CleanupOrchestration"),
			("Step", "ITSM/Ticket/FindDuplicates"),
			("Activity", "ITSM/Ticket/ResolveDuplicates"),
			("Workflow", "ITSM/Ticket/Dedup"),
			("Step", "ServiceNow/TableApi/Query"),
			("Step", "Ssh/ExecuteCommand"),
			("Activity", "Sftp/Download"),
			("Step", "Database/Query"),
			("Activity", "Email/MsgToText"),
			("Step", "Workflow/Purge"),
			("Activity", "Orchestration/GetState"),
			("Step", "JsonHttpGet"),
		];

		// Act
		string[] belowFloor =
		[
			.. floors
				.Select(floor => (floor.Kind, floor.AtLeast, Count: names.Count(declared => declared.Kind == floor.Kind)))
				.Where(static found => found.Count < found.AtLeast)
				.Select(static found => $"[{found.Kind}] {found.Count} found, at least {found.AtLeast} expected"),
		];

		// Assert
		Assert.True(belowFloor.Length == 0, ViolationMessage.Describe("Kinds of which the scan found fewer names than the floor", belowFloor));

		foreach ((string kind, string name) in known)
		{
			Assert.Contains(names, declared => declared.Kind == kind && declared.Name == name);
		}
	}

	/// <summary>
	/// Verifies that every grandfathered entry is still declared by a source, so that the list shrinks with the code and a renamed or removed name cannot stay on it.
	/// </summary>
	[Fact]
	public void GrandfatheredNames_ShouldAllStillBeDeclared()
	{
		// Arrange
		IReadOnlyList<DeclaredName> names = _realNames.Value;

		// Act
		List<string> stale = StaleEntries(names, _grandfathered);

		// Assert
		Assert.True(stale.Count == 0, ViolationMessage.Describe("Grandfathered names that no source declares any more", stale));
	}

	/// <summary>
	/// Verifies the shape of the held data: the words the core cannot enforce are not in its table, and an entry with a slash is under one of those words (a word the core holds covers its own names, so an entry under it would be redundant).
	/// </summary>
	[Fact]
	public void HeldWordsAndGrandfatheredNames_ShouldBeConsistent()
	{
		// Arrange
		FrozenSet<string> core = WordSet(_coreWords);
		FrozenSet<string> unenforced = WordSet(_unenforcedWords);

		// Act
		string[] shared = [.. _unenforcedWords.Where(core.Contains)];
		string[] redundant =
		[
			.. _grandfathered
				.Where(entry => entry.Name.Contains(SEPARATOR, StringComparison.Ordinal) && !unenforced.Contains(entry.Name[..entry.Name.IndexOf(SEPARATOR, StringComparison.Ordinal)]))
				.Select(static entry => $"[{entry.Kind}] {entry.Name}"),
		];

		// Assert
		Assert.True(shared.Length == 0, ViolationMessage.Describe("Words that are both in the table of the core and held as not enforced", shared));
		Assert.True(redundant.Length == 0, ViolationMessage.Describe("Grandfathered names with a slash whose first segment is not a word the core cannot enforce", redundant));
	}

	/// <summary>
	/// Verifies that the table of reserved first segments in the source of the core holds exactly the eight words that this file holds as fixed literals, so a word added to or dropped from the table fails here until this file changes with it.
	/// </summary>
	[Fact]
	public void CoreReservedTable_ShouldHoldExactlyTheWordsThisTestHolds()
	{
		// Arrange
		string root = ProjectReferenceGraph.Instance.RepositoryRoot;
		CSharpSourceFile source = CSharpSourceFile.Load(root, CORE_TABLE_FILE);

		// Act
		ReservedTable? table = ReadReservedTable(source);

		// Assert
		Assert.NotNull(table);
		Assert.True(table.Problems.Count == 0, ViolationMessage.Describe("Elements of the table of the core that this test cannot read", table.Problems));
		Assert.Equal(_coreWords.Order(StringComparer.Ordinal), table.Words.Order(StringComparer.Ordinal));
	}

	/// <summary>
	/// Verifies that the reader of the table finds the words of a table written as constants and literals in each form of array, and finds nothing when the table is not there.
	/// </summary>
	[Fact]
	public void ReadReservedTable_OnAProbe_FindsConstantsAndLiteralsOrNothing()
	{
		// Arrange
		CSharpSourceFile collection = Source("src/Probe/Names.cs", "namespace Probe; static class Names { private const string ONE = \"One\"; private static readonly string[] _reservedWords = [ONE, \"Two\", \"Three\"]; }");
		CSharpSourceFile explicitArray = Source("src/Probe/Names.cs", "namespace Probe; static class Names { private const string ONE = \"One\"; private static readonly string[] _reservedWords = new string[] { ONE, \"Two\" }; }");
		CSharpSourceFile implicitArray = Source("src/Probe/Names.cs", "namespace Probe; static class Names { private static readonly string[] _reservedWords = new[] { \"Two\", \"Three\" }; }");
		CSharpSourceFile missing = Source("src/Probe/Other.cs", "namespace Probe; static class Names { private static readonly string[] _words = [\"One\"]; }");

		// Act
		ReservedTable? fromCollection = ReadReservedTable(collection);
		ReservedTable? fromExplicitArray = ReadReservedTable(explicitArray);
		ReservedTable? fromImplicitArray = ReadReservedTable(implicitArray);
		ReservedTable? absent = ReadReservedTable(missing);

		// Assert
		Assert.NotNull(fromCollection);
		Assert.NotNull(fromExplicitArray);
		Assert.NotNull(fromImplicitArray);
		Assert.Equal(["One", "Two", "Three"], fromCollection.Words);
		Assert.Equal(["One", "Two"], fromExplicitArray.Words);
		Assert.Equal(["Two", "Three"], fromImplicitArray.Words);
		Assert.Empty(fromCollection.Problems);
		Assert.Empty(fromExplicitArray.Problems);
		Assert.Empty(fromImplicitArray.Problems);
		Assert.Null(absent);
	}

	/// <summary>
	/// Verifies that an element of the table that is not a literal or a constant with one literal value is a problem and never dropped, so a table that is changed to a form this test cannot read fails loudly.
	/// </summary>
	[Fact]
	public void ReadReservedTable_OnAnElementThatCannotBeResolved_ReportsEachOne()
	{
		// Arrange
		CSharpSourceFile source = Source(
			"src/Probe/Names.cs",
			string.Join(
				'\n',
				"namespace Probe;",
				"static class Names",
				"{",
				"private const string ONE = \"One\";",
				"private const string COMPUTED = ONE + \"x\";",
				"private static readonly string[] _reservedWords = [ONE, MISSING, COMPUTED, Compute(), .. Other, \"Two\"];",
				"}"));
		CSharpSourceFile notAnArray = Source("src/Probe/Names.cs", "namespace Probe; static class Names { private static readonly string[] _reservedWords = Compute(); }");
		CSharpSourceFile ambiguous = Source("src/Probe/Names.cs", "namespace Probe; static class Names { private const string TWICE = \"A\"; private static readonly string[] _reservedWords = [TWICE]; } static class Others { private const string TWICE = \"B\"; }");

		// Act
		ReservedTable? table = ReadReservedTable(source);
		ReservedTable? shape = ReadReservedTable(notAnArray);
		ReservedTable? twice = ReadReservedTable(ambiguous);

		// Assert
		Assert.NotNull(table);
		Assert.NotNull(shape);
		Assert.NotNull(twice);
		Assert.Equal(["One", "Two"], table.Words);
		Assert.Equal(
			[
				"the element 'MISSING' is neither a string literal nor a constant of the file with one literal value",
				"the element 'COMPUTED' is neither a string literal nor a constant of the file with one literal value",
				"the element 'Compute()' is neither a string literal nor a constant of the file with one literal value",
				"the element '.. Other' is neither a string literal nor a constant of the file with one literal value",
			],
			table.Problems);
		Assert.Empty(shape.Words);
		Assert.Equal(["the table is neither a collection expression nor an array with elements"], shape.Problems);
		Assert.Empty(twice.Words);
		Assert.Equal(["the element 'TWICE' is neither a string literal nor a constant of the file with one literal value"], twice.Problems);
	}

	/// <summary>
	/// Verifies that the scan reads a name written as a literal, as a qualified constant, as a bare constant, as the first argument, and under the long attribute name, and ignores every other attribute.
	/// </summary>
	[Fact]
	public void Collect_OnAProbe_ResolvesEveryWayOfWritingANameAndIgnoresOtherAttributes()
	{
		// Arrange
		CSharpSourceFile source = Source(
			"src/Probe/Probe.cs",
			string.Join(
				'\n',
				"namespace Probe;",
				"public static class Names { public const string STEP_ECHO = \"Acme/Echo\"; public const string BARE = \"Plain\"; public const string OTHER = \"Other/Name\"; }",
				"public interface IProbe",
				"{",
				"[Step(Name = \"Literal/Name\", Version = \"V1\")] void A();",
				"[Step(Name = Names.STEP_ECHO, Version = \"V1\")] void B();",
				"[Workflow(Name = BARE)] void C();",
				"[Activity(\"Positional/Name\")] void D();",
				"[Probe.OrchestrationAttribute(Name = Probe.Names.OTHER)] void E();",
				"[System.Obsolete] void F();",
				"[Other(Name = \"Ignored/Name\")] void G();",
				"}"));

		// Act
		List<DeclaredName> names = Collect([source]);

		// Assert
		Assert.Equal(
			[("Step", "Literal/Name", 5), ("Step", "Acme/Echo", 6), ("Workflow", "Plain", 7), ("Activity", "Positional/Name", 8), ("Orchestration", "Other/Name", 9)],
			names.Select(static declared => (declared.Kind, declared.Name, declared.Line)));
		Assert.All(names, static declared => Assert.Null(declared.Problem));
		Assert.All(names, static declared => Assert.Equal("src/Probe/Probe.cs", declared.File));
	}

	/// <summary>
	/// Verifies which argument of an attribute holds the name: the named argument <c>Name</c> wherever it stands, else the first positional argument, and never an argument that is written with a parameter name and a colon.
	/// </summary>
	[Fact]
	public void Collect_OnAnAttributeWithSeveralArguments_TakesTheNamedNameElseTheFirstPositionalOne()
	{
		// Arrange
		CSharpSourceFile source = Source(
			"src/Probe/Probe.cs",
			string.Join(
				'\n',
				"namespace Probe;",
				"public interface IProbe",
				"{",
				"[Activity(\"First/Name\", \"Second/Name\")] void A();",
				"[Step(\"Positional/Name\", Name = \"Named/Wins\")] void B();",
				"[Step(Version = \"V2\", Name = \"Later/Named\")] void C();",
				"[Workflow(description: \"Colon/Name\", \"After/Colon\")] void D();",
				"[Orchestration(description: \"Colon/Only\")] void E();",
				"}"));

		// Act
		List<DeclaredName> names = Collect([source]);

		// Assert
		Assert.Equal(
			[("Activity", "First/Name", 4, null), ("Step", "Named/Wins", 5, null), ("Step", "Later/Named", 6, null), ("Workflow", "After/Colon", 7, null), ("Orchestration", null, 8, "declares no name")],
			names.Select(static declared => (declared.Kind, declared.Name, declared.Line, declared.Problem)));
	}

	/// <summary>
	/// Verifies that a constant that two sources declare with the same value is not ambiguous, and that a constant that one source computes and another writes as a literal is, because the computed value is not known.
	/// </summary>
	[Fact]
	public void Collect_OnConstantsDeclaredMoreThanOnce_ResolvesTheSameValueAndReportsTheComputedOne()
	{
		// Arrange
		CSharpSourceFile source = Source(
			"src/Probe/Probe.cs",
			string.Join(
				'\n',
				"namespace Probe;",
				"public static class A { public const string SAME = \"Same/Name\"; public const string MIXED = \"Mixed/Name\"; public const string PLAIN = \"Plain/Name\"; public const int MIXED_NUMBER = 7; }",
				"public static class B { public const string SAME = \"Same/Name\"; public const string MIXED = A.PLAIN + \"x\"; public const string MIXED_NUMBER = \"Number/Name\"; }",
				"public interface IProbe",
				"{",
				"[Step(Name = SAME)] void A();",
				"[Step(Name = MIXED)] void B();",
				"[Step(Name = MIXED_NUMBER)] void C();",
				"}"));

		// Act
		List<DeclaredName> names = Collect([source]);

		// Assert
		Assert.Equal(
			[("Same/Name", 6, null), (null, 7, "names the constant 'MIXED', which sources declare with different values or with a value that is not a literal"), ("Number/Name", 8, null)],
			names.Select(static declared => (declared.Name, declared.Line, declared.Problem)));
	}

	/// <summary>
	/// Verifies that a name that is missing, computed, interpolated, a constant that no source declares as a literal, or a constant that two sources declare with different values, is a finding with its own text and never a skip.
	/// </summary>
	[Fact]
	public void Check_OnANameThatCannotBeResolved_ReportsEachOneWithItsReason()
	{
		// Arrange
		CSharpSourceFile source = Source(
			"src/Probe/Probe.cs",
			string.Join(
				'\n',
				"namespace Probe;",
				"public static class A { public const string DUPLICATE = \"One/Name\"; }",
				"public static class B { public const string DUPLICATE = \"Two/Name\"; public const string COMPUTED = A.DUPLICATE + \"x\"; }",
				"public interface IProbe",
				"{",
				"[Step(Name = DUPLICATE)] void A();",
				"[Step(Name = MISSING)] void B();",
				"[Step(Name = Compute())] void C();",
				"[Step] void D();",
				"[Step(Version = \"V1\")] void E();",
				"[Step(Name = $\"Acme/{x}\")] void F();",
				"[Step(Name = B.COMPUTED)] void G();",
				"}"));

		// Act
		List<string> violations = Check(Collect([source]), WordSet(["Acme"]), WordSet([]), FrozenSet<(string Kind, string Name)>.Empty);

		// Assert
		Assert.Equal(7, violations.Count);
		Assert.Contains("names the constant 'DUPLICATE', which sources declare with different values", violations[0], StringComparison.Ordinal);
		Assert.Contains("names the constant 'MISSING', which no source declares as a string literal", violations[1], StringComparison.Ordinal);
		Assert.Contains("has a name that is neither a string literal nor a constant", violations[2], StringComparison.Ordinal);
		Assert.Contains("declares no name", violations[3], StringComparison.Ordinal);
		Assert.Contains("declares no name", violations[4], StringComparison.Ordinal);
		Assert.Contains("has a name that is neither a string literal nor a constant", violations[5], StringComparison.Ordinal);
		Assert.Contains("names the constant 'COMPUTED', which no source declares as a string literal", violations[6], StringComparison.Ordinal);
		Assert.StartsWith("src/Probe/Probe.cs:6: [Step] names the constant 'DUPLICATE'", violations[0], StringComparison.Ordinal);
		Assert.StartsWith("src/Probe/Probe.cs:12: [Step] names the constant 'COMPUTED'", violations[6], StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the check reports a seeded name whose first segment is not reserved, for each of the four kinds, naming the word and the way out.
	/// </summary>
	/// <param name="kind">The kind of the attribute.</param>
	[Theory]
	[InlineData("Step")]
	[InlineData("Activity")]
	[InlineData("Workflow")]
	[InlineData("Orchestration")]
	public void Check_OnAFirstSegmentThatIsNotReserved_ReportsIt(string kind)
	{
		// Arrange
		List<DeclaredName> names = [new(kind, "Bogus/Name", "src/Probe/Probe.cs", 7, null)];

		// Act
		List<string> violations = Check(names, WordSet(["Acme"]), WordSet(["Zed"]), FrozenSet<(string Kind, string Name)>.Empty);

		// Assert
		string violation = Assert.Single(violations);
		Assert.Equal($"src/Probe/Probe.cs:7: [{kind}] 'Bogus/Name' starts with 'Bogus', which the core does not reserve: add the word to the table of the core and to this test, or grandfather the exact name", violation);
	}

	/// <summary>
	/// Verifies that a name under a word that the core cannot enforce, a bare name, and a name that starts with the separator are reported unless the kind and the exact name are grandfathered, and that a grandfathered name of one kind does not cover the same name of another.
	/// </summary>
	[Fact]
	public void Check_OnAnUnenforcedWordOrABareName_ReportsItUnlessGrandfatheredByKindAndName()
	{
		// Arrange
		FrozenSet<(string Kind, string Name)> grandfathered = new (string, string)[] { ("Step", "Zed/One"), ("Step", "Plain") }.ToFrozenSet();
		List<DeclaredName> names =
		[
			new("Step", "Zed/One", "src/Probe/A.cs", 1, null),
			new("Step", "Plain", "src/Probe/A.cs", 2, null),
			new("Step", "Zed/Two", "src/Probe/A.cs", 3, null),
			new("Activity", "Zed/One", "src/Probe/A.cs", 4, null),
			new("Step", "plain", "src/Probe/A.cs", 5, null),
			new("Workflow", "Other", "src/Probe/A.cs", 6, null),
			new("Step", "/Leading", "src/Probe/A.cs", 7, null),
		];

		// Act
		List<string> violations = Check(names, WordSet(["Acme"]), WordSet(["Zed"]), grandfathered);

		// Assert
		Assert.Equal(
			[
				"src/Probe/A.cs:3: [Step] 'Zed/Two' starts with 'Zed', a reserved word that the core cannot enforce: grandfather the exact name here, or enforce the word first",
				"src/Probe/A.cs:4: [Activity] 'Zed/One' starts with 'Zed', a reserved word that the core cannot enforce: grandfather the exact name here, or enforce the word first",
				"src/Probe/A.cs:5: [Step] 'plain' has no first segment: grandfather the exact name, or give it a pack",
				"src/Probe/A.cs:6: [Workflow] 'Other' has no first segment: grandfather the exact name, or give it a pack",
				"src/Probe/A.cs:7: [Step] '/Leading' has no first segment: grandfather the exact name, or give it a pack",
			],
			violations);
	}

	/// <summary>
	/// Verifies that a reserved word passes whatever its case, as the core compares it, and that a word of another spelling that merely contains a reserved word does not.
	/// </summary>
	[Fact]
	public void Check_OnAReservedWord_PassesInAnyCaseButNotAWordThatOnlyContainsIt()
	{
		// Arrange
		List<DeclaredName> names =
		[
			new("Step", "Acme/Echo", "src/Probe/A.cs", 1, null),
			new("Step", "acme/Echo", "src/Probe/A.cs", 2, null),
			new("Activity", "ACME/Echo/Deep", "src/Probe/A.cs", 3, null),
			new("Step", "AcmePlus/Echo", "src/Probe/A.cs", 4, null),
		];

		// Act
		List<string> violations = Check(names, WordSet(["Acme"]), WordSet([]), FrozenSet<(string Kind, string Name)>.Empty);

		// Assert
		string violation = Assert.Single(violations);
		Assert.StartsWith("src/Probe/A.cs:4: [Step] 'AcmePlus/Echo' starts with 'AcmePlus'", violation, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the stale-entry check lists exactly the entries that no declared name matches by kind and exact name.
	/// </summary>
	[Fact]
	public void StaleEntries_OnAListWithAGoneEntry_ListsOnlyThatEntry()
	{
		// Arrange
		List<DeclaredName> names = [new("Step", "Zed/One", "src/Probe/A.cs", 1, null), new("Activity", "Zed/Two", "src/Probe/A.cs", 2, null), new("Step", null, "src/Probe/A.cs", 3, "declares no name")];
		(string Kind, string Name)[] entries = [("Step", "Zed/One"), ("Step", "Zed/Two"), ("Activity", "Zed/Two")];

		// Act
		List<string> stale = StaleEntries(names, entries);

		// Assert
		Assert.Equal(["[Step] Zed/Two"], stale);
	}

	private static FrozenSet<string> WordSet(string[] words) => words.ToFrozenSet(StringComparer.OrdinalIgnoreCase);

	private static CSharpSourceFile Source(string path, string text) => CSharpSourceFile.Parse(path, text);

	private static List<CSharpSourceFile> LoadSources(string root) =>
	[
		.. RepositoryFiles.Enumerate(root, SCAN_ROOT)
			.Where(static path => path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
			.Select(path => CSharpSourceFile.Load(root, path)),
	];

	// Every string constant of the sources, by simple name, with the set of its values: a literal value is the text, a computed value (anything that is not a literal) is a null, because it is not known here. A name with two different values, or with a
	// computed value beside a literal one, is ambiguous, because the simple name cannot tell the declarations apart; a value that two sources declare alike is one value.
	private static Dictionary<string, HashSet<string?>> CollectConstants(IEnumerable<CSharpSourceFile> files)
	{
		Dictionary<string, HashSet<string?>> constants = new(StringComparer.Ordinal);

		foreach (CSharpSourceFile file in files)
		{
			foreach (FieldDeclarationSyntax field in file.Tree.GetRoot().DescendantNodes().OfType<FieldDeclarationSyntax>())
			{
				if (!field.Modifiers.Any(SyntaxKind.ConstKeyword) || !IsStringType(field.Declaration.Type))
				{
					continue;
				}

				foreach (VariableDeclaratorSyntax variable in field.Declaration.Variables)
				{
					string identifier = variable.Identifier.ValueText;

					if (!constants.TryGetValue(identifier, out HashSet<string?>? values))
					{
						values = new HashSet<string?>(StringComparer.Ordinal);
						constants[identifier] = values;
					}

					values.Add(variable.Initializer?.Value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression) ? literal.Token.ValueText : null);
				}
			}
		}

		return constants;
	}

	private static bool IsStringType(TypeSyntax type) => type switch
	{
		PredefinedTypeSyntax predefined => predefined.Keyword.IsKind(SyntaxKind.StringKeyword),
		IdentifierNameSyntax identifier => identifier.Identifier.ValueText == nameof(String),
		QualifiedNameSyntax qualified => qualified.ToString() == $"{nameof(System)}.{nameof(String)}",
		_ => false,
	};

	private static List<DeclaredName> Collect(IReadOnlyList<CSharpSourceFile> files)
	{
		Dictionary<string, HashSet<string?>> constants = CollectConstants(files);
		List<DeclaredName> names = [];

		foreach (CSharpSourceFile file in files)
		{
			foreach (AttributeSyntax attribute in file.Tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>())
			{
				string? kind = KindOf(attribute);

				if (kind is null)
				{
					continue;
				}

				ExpressionSyntax? argument = NameArgumentOf(attribute);
				(string? name, string? problem) = argument is null ? (null, "declares no name") : Resolve(argument, constants);

				names.Add(new DeclaredName(kind, name, file.RelativePath, CSharpSourceFile.LineOf(attribute), problem));
			}
		}

		return names;
	}

	private static string? KindOf(AttributeSyntax attribute)
	{
		string simple = attribute.Name switch
		{
			QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
			SimpleNameSyntax identifier => identifier.Identifier.ValueText,
			_ => string.Empty,
		};

		if (simple.EndsWith(ATTRIBUTE_SUFFIX, StringComparison.Ordinal))
		{
			simple = simple[..^ATTRIBUTE_SUFFIX.Length];
		}

		return _kinds.Contains(simple) ? simple : null;
	}

	// The argument that holds the name: the named argument Name, else the first positional argument.
	private static ExpressionSyntax? NameArgumentOf(AttributeSyntax attribute)
	{
		AttributeArgumentSyntax[] arguments = [.. attribute.ArgumentList?.Arguments ?? []];

		return (arguments.FirstOrDefault(static argument => argument.NameEquals?.Name.Identifier.ValueText == NAME_ARGUMENT)
			?? arguments.FirstOrDefault(static argument => argument.NameEquals is null && argument.NameColon is null))?.Expression;
	}

	private static (string? Name, string? Problem) Resolve(ExpressionSyntax expression, Dictionary<string, HashSet<string?>> constants)
	{
		if (expression is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
		{
			return (literal.Token.ValueText, null);
		}

		string? simple = expression switch
		{
			IdentifierNameSyntax identifier => identifier.Identifier.ValueText,
			MemberAccessExpressionSyntax access => access.Name.Identifier.ValueText,
			_ => null,
		};

		if (simple is null)
		{
			return (null, "has a name that is neither a string literal nor a constant");
		}

		if (!constants.TryGetValue(simple, out HashSet<string?>? values) || values.All(static value => value is null))
		{
			return (null, $"names the constant '{simple}', which no source declares as a string literal");
		}

		return values.Count == 1 ? (values.Single(), null) : (null, $"names the constant '{simple}', which sources declare with different values or with a value that is not a literal");
	}

	private static List<string> Check(IReadOnlyList<DeclaredName> names, FrozenSet<string> coreWords, FrozenSet<string> unenforcedWords, FrozenSet<(string Kind, string Name)> grandfathered)
	{
		List<string> violations = [];

		foreach (DeclaredName declared in names)
		{
			string where = $"{declared.File}:{declared.Line}: [{declared.Kind}]";

			if (declared.Name is null)
			{
				violations.Add($"{where} {declared.Problem}");
				continue;
			}

			if (grandfathered.Contains((declared.Kind, declared.Name)))
			{
				continue;
			}

			int slash = declared.Name.IndexOf(SEPARATOR, StringComparison.Ordinal);

			if (slash <= 0)
			{
				violations.Add($"{where} '{declared.Name}' has no first segment: grandfather the exact name, or give it a pack");
				continue;
			}

			string first = declared.Name[..slash];

			if (coreWords.Contains(first))
			{
				continue;
			}

			violations.Add(unenforcedWords.Contains(first)
				? $"{where} '{declared.Name}' starts with '{first}', a reserved word that the core cannot enforce: grandfather the exact name here, or enforce the word first"
				: $"{where} '{declared.Name}' starts with '{first}', which the core does not reserve: add the word to the table of the core and to this test, or grandfather the exact name");
		}

		return violations;
	}

	private static List<string> StaleEntries(IReadOnlyList<DeclaredName> names, IEnumerable<(string Kind, string Name)> entries) =>
	[
		.. entries
			.Where(entry => !names.Any(declared => declared.Kind == entry.Kind && declared.Name == entry.Name))
			.Select(static entry => $"[{entry.Kind}] {entry.Name}"),
	];

	// The words of the table of reserved first segments in the source of the core, in order, with a problem for every element that is not read, or null when the table is not found. An element is a string literal or a constant of the same file that has
	// one literal value; any other element, and any form of table other than a collection expression or an array with elements, is a problem and is never dropped.
	private static ReservedTable? ReadReservedTable(CSharpSourceFile file)
	{
		VariableDeclaratorSyntax? table = file.Tree.GetRoot().DescendantNodes().OfType<VariableDeclaratorSyntax>().FirstOrDefault(static variable => variable.Identifier.ValueText == CORE_TABLE_FIELD);

		if (table?.Initializer is null)
		{
			return null;
		}

		List<string> words = [];
		List<string> problems = [];
		SyntaxNode[]? elements = table.Initializer.Value switch
		{
			CollectionExpressionSyntax collection => [.. collection.Elements],
			ArrayCreationExpressionSyntax { Initializer: { } initializer } => [.. initializer.Expressions],
			ImplicitArrayCreationExpressionSyntax implicitArray => [.. implicitArray.Initializer.Expressions],
			_ => null,
		};

		if (elements is null || elements.Length == 0)
		{
			return new ReservedTable(words, ["the table is neither a collection expression nor an array with elements"]);
		}

		Dictionary<string, HashSet<string?>> constants = CollectConstants([file]);

		foreach (SyntaxNode element in elements)
		{
			ExpressionSyntax? value = element is ExpressionElementSyntax expressionElement ? expressionElement.Expression : element as ExpressionSyntax;

			if (value is LiteralExpressionSyntax literal && literal.IsKind(SyntaxKind.StringLiteralExpression))
			{
				words.Add(literal.Token.ValueText);
			}
			else if (value is IdentifierNameSyntax identifier && constants.TryGetValue(identifier.Identifier.ValueText, out HashSet<string?>? values) && values.Count == 1 && values.Single() is { } word)
			{
				words.Add(word);
			}
			else
			{
				problems.Add($"the element '{element}' is neither a string literal nor a constant of the file with one literal value");
			}
		}

		return new ReservedTable(words, problems);
	}
}
