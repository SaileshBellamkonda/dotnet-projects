// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests loading schema documents.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SchemaLoadingTests
{
	/// <summary>The sample schema loads with its types.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-001")]
	public async Task LoadAsync_ShouldLoadTheSampleSchema()
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(Schemas.CONFIG, "Config").ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
		Assert.Equal(["Config", "Env", "Listen"], Assert.IsType<LodeSchema>(result.Schema).TypeNames.Order(StringComparer.Ordinal));
	}

	/// <summary>A schema calls no host function.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-002")]
	public async Task LoadAsync_ShouldGiveASchemaNoHostFunctions()
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync("type T: int\nlet x: (host.env(\"A\"))").ConfigureAwait(true);

		Assert.Equal(["GBLD0405"], Schemas.Codes(result.Diagnostics));
		Assert.Null(result.Schema);
	}

	/// <summary>The types of an imported schema are visible, and not those that it imports.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-003")]
	public async Task LoadAsync_ShouldSeeTheTypesOfAnImportAndNotWhatItImports()
	{
		SchemaImportResolver resolver = new(("a.lode", "import \"b.lode\" as b\ntype A: int"), ("b.lode", "type B: int"));

		LodeSchemaLoadResult found = await Schemas.LoadAsync("import \"a.lode\" as a\ntype T: {x: A}", resolver: resolver).ConfigureAwait(true);
		LodeSchemaLoadResult hidden = await Schemas.LoadAsync("import \"a.lode\" as a\ntype U: {y: B}", "U", resolver: resolver).ConfigureAwait(true);

		Assert.Empty(found.Diagnostics);
		Assert.Equal(["GBLD0510@2:13"], Schemas.Where(hidden.Diagnostics));
	}

	/// <summary>A schema loads its imports with the limit of a schema.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-IMPORT-017")]
	public async Task LoadAsync_ShouldTellTheImportResolverTheMostBytesOfASchema()
	{
		SchemaImportResolver resolver = new(("a.lode", "type A: int"));

		await Schemas.LoadAsync("import \"a.lode\" as a\ntype T: {x: A}", limits: new LodeLimits { MaxSchemaBytes = 500 }, resolver: resolver).ConfigureAwait(true);

		Assert.Equal([500], resolver.MaxBytes);
	}

	/// <summary>Unknown and duplicate type names are errors.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-SCHEMA-004")]
	[InlineData("type T: {a: Nope}", "GBLD0510@1:13")]
	[InlineData("type T: int\ntype T: int", "GBLD0414@2:6")]
	[InlineData("type int: string", "GBLD0414@1:6")]
	public async Task LoadAsync_ShouldRefuseUnknownAndDuplicateNames(string schema, string expected)
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
		Assert.Null(result.Schema);
	}

	/// <summary>A type that refers to itself without passing through data is an error.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-SCHEMA-005")]
	[InlineData("type A: B\ntype B: A", "GBLD0516@2:9")]
	[InlineData("type A: A | int", "GBLD0516@1:9")]
	public async Task LoadAsync_ShouldRefuseTypeCycles(string schema, string expected)
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema, "A").ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
	}

	/// <summary>A cycle through a field is allowed.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-005")]
	public async Task LoadAsync_ShouldAllowACycleThroughData()
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync("type N: {next?: N}", "N").ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
		Assert.NotNull(result.Schema);
	}

	/// <summary>A range with its lower bound above its upper bound is an error.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-SCHEMA-006")]
	[InlineData("type T: int & 5..1", "GBLD0517@1:15")]
	[InlineData("type T: list<int> & len(3..2)", "GBLD0517@1:25")]
	public async Task LoadAsync_ShouldRefuseAnEmptyRange(string schema, string expected)
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
	}

	/// <summary>A term that can never be used is an error at the term.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-SCHEMA-007")]
	[InlineData("type T: @date(string)", "GBLD0518@1:9")]
	[InlineData("type T: 1..\"z\"", "GBLD0518@1:9")]
	[InlineData("type T: true..false", "GBLD0518@1:9")]
	[InlineData("type T: map<int, string>", "GBLD0518@1:13")]
	public async Task LoadAsync_ShouldRefuseInvalidTypeTerms(string schema, string expected)
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
	}

	/// <summary>A pattern that cannot be built, or one too many, is found at load.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-008")]
	public async Task LoadAsync_ShouldCheckPatternsWhenTheSchemaLoads()
	{
		LodeSchemaLoadResult wrong = await Schemas.LoadAsync("type T: string & =~\"(\"").ConfigureAwait(true);
		LodeSchemaLoadResult many = await Schemas.LoadAsync("type T: {a: string & =~\"a\"; b: string & =~\"b\"}", limits: new LodeLimits { MaxPatterns = 1 }).ConfigureAwait(true);

		Assert.Equal(["GBLD0412"], Schemas.Codes(wrong.Diagnostics));
		Assert.Equal(["GBLD0027"], Schemas.Codes(many.Diagnostics));
	}

	/// <summary>A default that does not satisfy its field is an error at load.</summary>
	/// <param name="schema">The schema.</param>
	/// <param name="expected">The diagnostic.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-SCHEMA-009")]
	[InlineData("type T: {a: int = \"x\"}", "GBLD0501@1:19")]
	[InlineData("type T: {a: int & 1..2 = 3}", "GBLD0502@1:26")]
	public async Task LoadAsync_ShouldCheckDefaults(string schema, string expected)
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema).ConfigureAwait(true);

		Assert.Equal([expected], Schemas.Where(result.Diagnostics));
		Assert.Null(result.Schema);
	}

	/// <summary>A default that would be completed without end is an error.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-010")]
	public async Task LoadAsync_ShouldRefuseADefaultThatCompletesItself()
	{
		LodeSchemaLoadResult result = await Schemas.LoadAsync("type Tree: {child: Tree = {}}", "Tree").ConfigureAwait(true);

		Assert.Equal(["GBLD0519"], Schemas.Codes(result.Diagnostics));
	}

	/// <summary>A schema larger than the limit is refused without being parsed.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-SCHEMA-011")]
	public async Task LoadAsync_ShouldNotParseASchemaThatIsTooLarge()
	{
		string schema = "type T: ???".PadRight(65, ' ');

		LodeSchemaLoadResult result = await Schemas.LoadAsync(schema, limits: new LodeLimits { MaxSchemaBytes = 64 }).ConfigureAwait(true);

		Assert.Equal(["GBLD0514"], Schemas.Codes(result.Diagnostics));
	}
}
