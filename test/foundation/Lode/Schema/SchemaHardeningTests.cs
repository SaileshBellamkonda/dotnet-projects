// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests what hostile or unusual schemas and documents do.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchemaHardeningTests
{
	/// <summary>A default sees the names of the schema, and no host function or unknown name.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="expected">The code.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-SCHEMA-002")]
	[InlineData("type T: {a: string = (host.env(\"A\"))}", "GBLD0405")]
	[InlineData("type T: {a: int = (nope)}", "GBLD0401")]
	[InlineData("type T: {a: {b: list<int> = [(nope.x)]}}", "GBLD0401")]
	public async Task LoadAsync_ShouldCheckTheNamesOfADefault(string schema, string expected)
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Codes(result.Diagnostics));
		Assert.Null(result.Schema);
	}

	/// <summary>A default is filled with what its expression gives, and with the defaults of its own type.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-001")]
	public async Task ValidateAsync_ShouldFillAComputedAndCompletedDefault()
	{
		LodeReadResult result = await Schemas.ValidateAsync("let d: 5\ntype P: {x: int = (d + 1); y: int = 2}\ntype T: {p: P = {y: 3}}", "{}").ConfigureAwait(true);

		Assert.Equal("p:{y:3;x:6}", Schemas.Compact(result.Document));
	}

	/// <summary>A rule runs for each value of its type, with the values of that one.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-011")]
	public async Task ValidateAsync_ShouldRunARuleForEachValue()
	{
		LodeReadResult result = await Schemas.ValidateAsync("type P: int where (value > 1)\ntype T: list<P>", "[2, 0, 3, 1]").ConfigureAwait(true);

		Assert.Equal(["GBLD0507@1:5", "GBLD0507@1:11"], Schemas.Where(result.Diagnostics));
	}

	/// <summary>A rule of an alternative decides whether it matches, and the root of the document is seen there.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-009")]
	public async Task ValidateAsync_ShouldTryTheRulesOfAnAlternative()
	{
		const string SCHEMA = "type A: {n: int; k: int = 1} where (n > $.min)\ntype B: {n: int; k: int = 2}\ntype T: {min: int; v: A | B}";

		LodeReadResult first = await Schemas.ValidateAsync(SCHEMA, "min: 3\nv: {n: 4}").ConfigureAwait(true);
		LodeReadResult second = await Schemas.ValidateAsync(SCHEMA, "min: 3\nv: {n: 2}").ConfigureAwait(true);

		Assert.Equal("min:3;v:{n:4;k:1}", Schemas.Compact(first.Document));
		Assert.Equal("min:3;v:{n:2;k:2}", Schemas.Compact(second.Document));
	}

	/// <summary>A faulty default is reported once, also when an alternative holds it.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-009")]
	public async Task LoadAsync_ShouldReportADefaultOfAnAlternativeOnce()
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync("type T: {v: A | int = {}}\ntype A: {b: int = \"x\"}").ConfigureAwait(true);

		Assert.Equal(["GBLD0501"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>A pattern that stands in many places counts and is built once.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-008")]
	public async Task LoadAsync_ShouldCountAPatternOnce()
	{
		string schema = "type T: {" + string.Join("; ", Enumerable.Range(0, 200).Select(n => FormattableString.Invariant($"a{n}: string & =~\"a\""))) + "}";

		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema, limits: new LodeLimits { MaxPatterns = 1 }).ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
	}

	/// <summary>Types that gather the tags of one another are bounded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-005")]
	public async Task LoadAsync_ShouldBoundTheTagsThatTypesGather()
	{
		string schema = string.Concat(Enumerable.Range(0, 200).Select(n => FormattableString.Invariant($"type A{n}: @t{n} | A{n + 1}\n"))) + "type A200: @z";

		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema, "A0", new LodeLimits { MaxNodes = 2000 }).ConfigureAwait(true);

		Assert.Equal(["GBLD0012"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>A long chain of type names ends at the depth limit.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-015")]
	public async Task ValidateAsync_ShouldCountTheNamesThatItFollows()
	{
		string schema = string.Concat(Enumerable.Range(0, 2000).Select(n => FormattableString.Invariant($"type A{n}: A{n + 1}\n"))) + "type A2000: int";

		LodeReadResult result = await Schemas.ValidateAsync(schema, "1", "A0").ConfigureAwait(true);

		Assert.Equal(["GBLD0028"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>A rule of an imported type that fails is reported in the validated document.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-003")]
	public async Task ValidateAsync_ShouldUseTheTypesOfAnImport()
	{
		SchemaImportResolver resolver = new(("p.lode", "type Port: int & 1..10 where (value % 2 == 0)"));
		LodeSchemaLoadResult loaded = await Schemas.LoadAsync("import \"p.lode\" as p\ntype T: {port: Port = 4}", resolver: resolver).ConfigureAwait(true);
		LodeSchema schema = Assert.IsType<LodeSchema>(loaded.Schema);

		LodeReadResult result = await schema.ValidateAsync("port: 3"u8.ToArray(), "data", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["GBLD0507@1:7"], Schemas.Where(result.Diagnostics));
		Assert.Equal("data", result.Diagnostics[0].Source);
	}

	/// <summary>A value that is built in code is validated, and gets its defaults.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-001")]
	public async Task ValidateAsync_ShouldValidateAValueOfAProgram()
	{
		LodeSchemaLoadResult loaded = await Schemas.LoadAsync("type T: {a: int; b: int = 2}").ConfigureAwait(true);
		LodeSchema schema = Assert.IsType<LodeSchema>(loaded.Schema);
		LodeMap value = new([new("a", new LodeInteger(1))]);

		LodeReadResult result = await schema.ValidateAsync(value, TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal("a:1;b:2", Schemas.Compact(result.Document));
		Assert.Single(value.Entries);
	}

	/// <summary>A rule inside an alternative sees the validated document with the defaults around the union.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="document">The document.</param>
	/// <param name="expected">The validated value.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-VALID-009")]
	[InlineData("type A: {n: int} where ($.k == 1)\ntype T: {k: int = 1; v: A | int}", "v: {n: 1}", "v:{n:1};k:1")]
	[InlineData("type A: {n: int} where ($.rows[0].k == 1)\ntype T: {v: A | int; rows: list<{k: int = 1}>}", "v: {n: 1}\nrows: [{}]", "v:{n:1};rows:[{k:1}]")]
	[InlineData("type A: {n: int} where ($.k == 1)\ntype T: {k: int = 1; v: A | int} | string", "v: {n: 1}", "v:{n:1};k:1")]
	[InlineData("type A: {n: int} where ($.m.a.k == 1)\ntype T: {v: A | int; m: map<string, {k: int = 1}>}", "v: {n: 1}\nm: {a: {}}", "v:{n:1};m:{a:{k:1}}")]
	[InlineData("type A: {n: int; m: int = 2} where ($.v.m == 2)\ntype T: {v: A | int}", "v: {n: 1}", "v:{n:1;m:2}")]
	public async Task ValidateAsync_ShouldGiveARuleOfAnAlternativeTheDefaultsAroundIt(string schema, string document, string expected)
	{
		LodeReadResult result = await Schemas.ValidateAsync(schema, document).ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
		Assert.Equal(expected, Schemas.Compact(result.Document));
	}

	/// <summary>The text of a rule ends at its parenthesis, whatever a comment behind it holds.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-VALID-011")]
	public async Task ValidateAsync_ShouldNameARuleWithoutTheCommentBehindIt()
	{
		LodeReadResult result = await Schemas.ValidateAsync("type T: {a: int} where (a > 1) // see (b)\n", "a: 0").ConfigureAwait(true);

		LodeDiagnostic violation = Assert.Single(result.Diagnostics);
		Assert.Contains("(a > 1)", violation.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("see", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>The bytes of the schema count towards the total input.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-011")]
	public async Task LoadAsync_ShouldCountTheSchemaTowardsTheTotalBytes()
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync("type T: int", limits: new LodeLimits { MaxTotalBytes = 8 }).ConfigureAwait(true);

		Assert.Equal(["GBLD0019"], Schemas.Codes(result.Diagnostics));
		Assert.Null(result.Schema);
	}
}
