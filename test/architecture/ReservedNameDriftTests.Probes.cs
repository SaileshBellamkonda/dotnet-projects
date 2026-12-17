// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace GoldBull.Architecture;

public partial class ReservedNameDriftTests
{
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
}
