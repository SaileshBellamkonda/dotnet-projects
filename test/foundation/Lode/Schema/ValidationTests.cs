// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Reading;
using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests validating documents against a schema.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ValidationTests
{
	/// <summary>A valid document gets the absent defaults after its own fields.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-001")]
	public async Task ValidateAsync_ShouldFillTheDefaultsAfterTheWrittenFields()
	{
		const string DOCUMENT = "name: \"orders-api\"\nenv: \"prod\"\nreplicas: 3\nlisten { port: 8080 }\ntags: [\"eu\"]";

		LodeReadResult result = await Schemas.ValidateAsync(Schemas.CONFIG, DOCUMENT, "Config").ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
		Assert.Equal("name:\"orders-api\";env:\"prod\";replicas:3;listen:{port:8080;host:\"127.0.0.1\"};tags:[\"eu\"];timeout:30s", Schemas.Compact(result.Document));
	}

	/// <summary>Every violation is reported, at its value and with its path.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-002")]
	public async Task ValidateAsync_ShouldReportEveryViolation()
	{
		const string DOCUMENT = "name: \"orders-api\"\nreplicas: 100\nlisten { port: 70000 }\ntags: [\"eu\"]";

		LodeReadResult result = await Schemas.ValidateAsync(Schemas.CONFIG, DOCUMENT, "Config").ConfigureAwait(true);

		Assert.Equal(["GBLD0502@2:11", "GBLD0502@3:16"], Schemas.Where(result.Diagnostics));
		Assert.Equal(["replicas", "listen.port"], result.Diagnostics.Select(d => d.Path));
		Assert.Null(result.Document);
	}

	/// <summary>Each built-in type takes its own kind and converts nothing.</summary>
	/// <param name="type">The type.</param>
	/// <param name="value">The value.</param>
	/// <param name="expected">The code, or empty for a match.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-003")]
	[InlineData("any", "null", "")]
	[InlineData("bool", "true", "")]
	[InlineData("int", "1", "")]
	[InlineData("int", "1.0", "GBLD0501")]
	[InlineData("number", "1", "")]
	[InlineData("number", "1.5", "")]
	[InlineData("number", "\"1\"", "GBLD0501")]
	[InlineData("float", "@f64(\"inf\")", "")]
	[InlineData("float", "1.0", "GBLD0501")]
	[InlineData("string", "\"a\"", "")]
	[InlineData("bytes", "b\"AQID\"", "")]
	[InlineData("datetime", "2026-12-12T09:00:00Z", "")]
	[InlineData("date", "2026-12-12", "")]
	[InlineData("time", "09:00:00", "")]
	[InlineData("duration", "30s", "")]
	[InlineData("duration", "\"30s\"", "GBLD0501")]
	[InlineData("uuid", "@uuid(\"3f2b8c1e-4d5a-4c7e-9a10-2b6f0d8e7a11\")", "")]
	[InlineData("ip", "@ip(\"::1\")", "")]
	[InlineData("uri", "@uri(\"a/b\")", "")]
	public async Task ValidateAsync_ShouldMatchBuiltInTypesByKind(string type, string value, string expected)
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {v: " + type + "}", "v: " + value).ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Codes(result.Diagnostics)));
	}

	/// <summary>Each constraint has its code.</summary>
	/// <param name="type">The type.</param>
	/// <param name="value">The value.</param>
	/// <param name="expected">The code, or empty for a match.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-004")]
	[InlineData("int & 1..10", "0", "GBLD0502")]
	[InlineData("int & > 5", "5", "GBLD0502")]
	[InlineData("string & =~\"^a\"", "\"b\"", "GBLD0503")]
	[InlineData("list<int> & len(2)", "[1]", "GBLD0504")]
	[InlineData("\"a\"", "\"b\"", "GBLD0508")]
	[InlineData("int & != 0", "0", "GBLD0520")]
	[InlineData("!= 0", "0.0", "")]
	public async Task ValidateAsync_ShouldReportEachConstraint(string type, string value, string expected)
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {v: " + type + "}", "v: " + value).ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Codes(result.Diagnostics)));
	}

	/// <summary>Each failing term of a conjunction is reported.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-005")]
	public async Task ValidateAsync_ShouldReportEveryTermOfAConjunction()
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {v: string & len(1..2) & =~\"^a\"}", "v: \"bbb\"").ConfigureAwait(true);

		Assert.Equal(["GBLD0503", "GBLD0504"], Schemas.Codes(result.Diagnostics).Order(StringComparer.Ordinal));
	}

	/// <summary>A constraint on a value of another kind is a kind error.</summary>
	/// <param name="type">The type.</param>
	/// <param name="value">The value.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-006")]
	[InlineData("any & 1..5", "\"a\"")]
	[InlineData("any & len(1)", "5")]
	[InlineData("any & =~\"a\"", "5")]
	public async Task ValidateAsync_ShouldRefuseAConstraintOnTheWrongKind(string type, string value)
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {v: " + type + "}", "v: " + value).ConfigureAwait(true);

		Assert.Equal(["GBLD0501"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>Records require their fields and are closed.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-007")]
	[InlineData("{}", "GBLD0505@1:1")]
	[InlineData("{a: 1; c: 2}", "GBLD0506@1:8")]
	[InlineData("{a: 1; b: null}", "GBLD0501@1:11")]
	public async Task ValidateAsync_ShouldCheckTheFieldsOfARecord(string document, string expected)
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {a: int; b?: int}", document).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
	}

	/// <summary>Each element of a list, and each key and value of a map, is checked.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-008")]
	public async Task ValidateAsync_ShouldCheckElementsKeysAndValues()
	{
		LodeReadResult list = await Schemas.ValidateAsync("type T: {v: list<int>}", "v: [1, \"a\", \"b\"]").ConfigureAwait(true);
		LodeReadResult map = await Schemas.ValidateAsync("type T: map<string & len(1), int>", "a: 1\nbb: \"x\"").ConfigureAwait(true);

		Assert.Equal(["GBLD0501", "GBLD0501"], Schemas.Codes(list.Diagnostics));
		Assert.Equal(["v[1]", "v[2]"], list.Diagnostics.Select(d => d.Path));
		Assert.Equal(["GBLD0504", "GBLD0501"], Schemas.Codes(map.Diagnostics));
	}

	/// <summary>A union takes the first alternative that matches, with its defaults only.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-009")]
	public async Task ValidateAsync_ShouldUseTheFirstAlternativeThatMatches()
	{
		LodeReadResult literal = await Schemas.ValidateAsync("type T: {v: \"dev\" | \"prod\"}", "v: \"test\"").ConfigureAwait(true);
		LodeReadResult record = await Schemas.ValidateAsync("type T: {a: int; b: int = 1} | {a: string; c: int = 2}", "a: \"x\"").ConfigureAwait(true);

		Assert.Equal(["GBLD0508"], Schemas.Codes(literal.Diagnostics));
		Assert.Empty(record.Diagnostics);
		Assert.Equal("a:\"x\";c:2", Schemas.Compact(record.Document));
	}

	/// <summary>A tagged value is checked against the alternative of its tag alone.</summary>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-010")]
	[InlineData("v: @Put({})", "GBLD0509@1:4")]
	[InlineData("v: @Get({})", "GBLD0505@1:9")]
	[InlineData("w: @Off(null)", "GBLD0501@1:4")]
	public async Task ValidateAsync_ShouldChooseATaggedAlternativeByItsTag(string document, string expected)
	{
		const string SCHEMA = "type H: {path: string}\ntype Route: @Get(H) | @Post(H)\ntype T: {v?: Route; w?: @Off}";

		LodeReadResult result = await Schemas.ValidateAsync(SCHEMA, document).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
	}

	/// <summary>Each where clause that fails is reported at the value.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="document">The document.</param>
	/// <param name="expected">The diagnostics.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-011")]
	[InlineData(Schemas.CONFIG, "name: \"a\"\nenv: \"prod\"\nreplicas: 1\nlisten { port: 80 }\ntags: []", "GBLD0507@1:1")]
	[InlineData("type Port: int where (value % 2 == 0)\ntype Config: {port: Port}", "port: 3", "GBLD0507@1:7")]
	[InlineData("type Config: {a: int} where (a > 1) where (a > 2)", "a: 0", "GBLD0507@1:1,GBLD0507@1:1")]
	public async Task ValidateAsync_ShouldRunTheWhereClauses(string schema, string document, string expected)
	{
		LodeReadResult result = await Schemas.ValidateAsync(schema, document, "Config").ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Where(result.Diagnostics)));
	}

	/// <summary>A where clause sees the fields by name, and an absent one as null.</summary>
	/// <param name="clause">The clause.</param>
	/// <param name="expected">The code, or empty when the rule holds.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-012")]
	[InlineData("(c > 1)", "GBLD0401")]
	[InlineData("(a + 1)", "GBLD0403")]
	[InlineData("($.b == 1)", "GBLD0408")]
	[InlineData("(b == null)", "")]
	public async Task ValidateAsync_ShouldGiveAWhereClauseItsNames(string clause, string expected)
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {a: int; b?: int} where " + clause, "a: 1").ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Codes(result.Diagnostics)));
	}

	/// <summary>A rule does not run on a value whose fields failed.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-013")]
	public async Task ValidateAsync_ShouldSkipTheRulesOfAValueWhoseFieldsFailed()
	{
		const string DOCUMENT = "name: \"a\"\nenv: \"prod\"\nreplicas: 100\nlisten { port: 80 }\ntags: []";

		LodeReadResult result = await Schemas.ValidateAsync(Schemas.CONFIG, DOCUMENT, "Config").ConfigureAwait(true);

		Assert.Equal(["GBLD0502"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>Validation is charged steps, also for the alternatives that it tries.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-014")]
	public async Task ValidateAsync_ShouldStopAtTheStepBudget()
	{
		string list = "v: [" + string.Join(", ", Enumerable.Repeat("1", 1000)) + "]";
		string nested = "v: " + string.Concat(Enumerable.Repeat("{n: ", 30)) + "1" + new string('}', 30);

		LodeReadResult small = await Schemas.ValidateAsync("type T: {v: list<int>}", list, limits: new LodeLimits { MaxValidationSteps = 100 }).ConfigureAwait(true);
		Task<LodeReadResult> union = Task.Run(
			() => Schemas.ValidateAsync("type U: {n?: U; a?: int} | {n?: U; b?: int}\ntype T: {v: U}", nested),
			TestContext.Current.CancellationToken);
		LodeReadResult deep = await union.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["GBLD0023"], Schemas.Codes(small.Diagnostics));
		Assert.Equal(["GBLD0023"], Schemas.Codes(deep.Diagnostics));
	}

	/// <summary>The depth of validation is bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-015")]
	public async Task ValidateAsync_ShouldBoundTheDepth()
	{
		string nested = string.Concat(Enumerable.Repeat("{n: ", 20)) + "{}" + new string('}', 20);

		LodeReadResult result = await Schemas.ValidateAsync("type T: {n?: T}", nested, limits: new LodeLimits { MaxEvaluationDepth = 8 }).ConfigureAwait(true);

		Assert.Equal(["GBLD0028"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>No more diagnostics than the limit are kept.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-016")]
	public async Task ValidateAsync_ShouldBoundTheDiagnostics()
	{
		string list = "v: [" + string.Join(", ", Enumerable.Repeat("\"a\"", 1000)) + "]";

		LodeReadResult result = await Schemas.ValidateAsync("type T: {v: list<int>}", list).ConfigureAwait(true);

		Assert.Equal(101, result.Diagnostics.Count);
		Assert.Equal("GBLD0024", result.Diagnostics[100].Code);
		Assert.Null(result.Document);
	}

	/// <summary>Filled values count towards the number of values.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-017")]
	public async Task ValidateAsync_ShouldCountTheFilledValues()
	{
		LodeReadResult result = await Schemas.ValidateAsync(
			"type T: list<{a: int = 1; b: int = 2; c: int = 3}>",
			"[{}, {}, {}, {}, {}]",
			limits: new LodeLimits { MaxNodes = 10 }).ConfigureAwait(true);

		Assert.Equal(["GBLD0012"], Schemas.Codes(result.Diagnostics));
	}
}
