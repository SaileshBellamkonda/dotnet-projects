// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Tests documents that name their schema.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ReferenceValidationTests
{
	private const string SCHEMA = "type T: {a: int}";

	/// <summary>Without a resolver nothing is loaded.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-001")]
	public async Task ValidateReferencedAsync_ShouldReportAReferenceWithoutAResolver()
	{
		LodeReadResult result = await ValidateAsync("%schema \"a.lode#T\"\na: 1", new LodeSchemaOptions()).ConfigureAwait(true);

		Assert.Equal(["GBLD0511@1:9"], Schemas.Where(result.Diagnostics));
		Assert.Null(result.Document);
	}

	/// <summary>The fragment selects the type, or else the program does.</summary>
	/// <param name="reference">The reference.</param>
	/// <param name="typeName">The type of the program, or null.</param>
	/// <param name="expected">The code, or empty.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-002")]
	[InlineData("s.lode#T", null, "")]
	[InlineData("s.lode", "T", "")]
	[InlineData("s.lode", null, "GBLD0510")]
	[InlineData("s.lode#Nope", "T", "GBLD0510")]
	public async Task ValidateReferencedAsync_ShouldSelectTheType(string reference, string? typeName, string expected)
	{
		ArgumentNullException.ThrowIfNull(expected);
		SchemaDictionaryResolver resolver = new(("s.lode", SCHEMA));

		LodeReadResult result = await ValidateAsync("%schema \"" + reference + "\"\na: 1", new LodeSchemaOptions { SchemaResolver = resolver, TypeName = typeName }).ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Codes(result.Diagnostics)));
		Assert.Equal(expected.Length == 0 ? "a:1" : null, Schemas.Compact(result.Document));
	}

	/// <summary>A document that does not read is not validated, and nothing is loaded for it.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-002")]
	public async Task ValidateReferencedAsync_ShouldLoadNothingForAFaultyDocument()
	{
		SchemaDictionaryResolver resolver = new(("s.lode", SCHEMA));

		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\"\na: (", new LodeSchemaOptions { SchemaResolver = resolver }).ConfigureAwait(true);

		Assert.NotEmpty(result.Diagnostics);
		Assert.Empty(resolver.Asked);
	}

	/// <summary>A violation points into the document, not into the schema.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-002")]
	public async Task ValidateReferencedAsync_ShouldReportViolationsOfTheDocument()
	{
		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\"\na: \"x\"", Options(SCHEMA)).ConfigureAwait(true);

		Assert.Equal(["GBLD0501@2:4"], Schemas.Where(result.Diagnostics));
		Assert.Equal("data", result.Diagnostics[0].Source);
	}

	/// <summary>A resolver that does not answer ends at the time limit, also when it ignores cancellation.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-017")]
	public async Task ValidateReferencedAsync_ShouldEndAtTheTimeLimit()
	{
		LodeSchemaOptions options = new() { SchemaResolver = new SilentResolver(), Limits = new LodeLimits { ResolveTimeout = TimeSpan.FromMilliseconds(100) } };

		Task<LodeReadResult> validation = ValidateAsync("%schema \"s.lode#T\"\na: 1", options);
		LodeReadResult result = await validation.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["GBLD0025@1:9"], Schemas.Where(result.Diagnostics));
	}

	/// <summary>The pin is checked over the bytes as received, before they are read.</summary>
	/// <param name="schema">The bytes of the schema.</param>
	/// <param name="right">Whether the pin is that of the bytes.</param>
	/// <param name="expected">The codes.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-018")]
	[InlineData(SCHEMA, true, "")]
	[InlineData(SCHEMA, false, "GBLD0513")]
	[InlineData("type (((", false, "GBLD0513")]
	public async Task ValidateReferencedAsync_ShouldCheckThePin(string schema, bool right, string expected)
	{
		ArgumentNullException.ThrowIfNull(schema);
		string pin = right ? Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(schema))) : new string('0', 64);

		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\" sha256:" + pin + "\na: 1", Options(schema)).ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Codes(result.Diagnostics)));
	}

	/// <summary>A schema above the limit is refused, whatever the resolver returns.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-016")]
	public async Task ValidateReferencedAsync_ShouldRefuseALargeSchema()
	{
		LodeSchemaOptions options = new() { SchemaResolver = new SchemaDictionaryResolver(("s.lode", SCHEMA)), Limits = new LodeLimits { MaxSchemaBytes = 4 } };

		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\"\na: 1", options).ConfigureAwait(true);

		Assert.Equal(["GBLD0514@1:9"], Schemas.Where(result.Diagnostics));
	}

	/// <summary>The schema that is named counts as an import, and it cannot use what loads the imports of the program.</summary>
	/// <param name="imports">Whether there is an import resolver.</param>
	/// <param name="maxImports">The limit.</param>
	/// <param name="expected">The codes.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-020")]
	[InlineData(false, 2, "GBLD0410")]
	[InlineData(true, 1, "GBLD0017")]
	[InlineData(true, 2, "GBLD0410")]
	public async Task ValidateReferencedAsync_ShouldCountTheSchemaAsAnImport(bool imports, int maxImports, string expected)
	{
		SchemaDictionaryResolver resolver = new(("s.lode", "%schema \"third.lode\"\nimport \"i.lode\" as i\ntype T: {a: N}"));
		SchemaImportResolver importer = new(("i.lode", "type N: int"));
		LodeSchemaOptions options = new()
		{
			SchemaResolver = resolver,
			ImportResolver = imports ? importer : null,
			Limits = new LodeLimits { MaxImports = maxImports },
		};

		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\"\na: 1", options).ConfigureAwait(true);

		Assert.Equal(expected, string.Join(",", Schemas.Codes(result.Diagnostics)));
		Assert.Equal(["s.lode"], resolver.Asked);
		Assert.Empty(importer.Asked);
	}

	/// <summary>The directive of a schema is ignored.</summary>
	/// <returns>A task.</returns>
	[Fact]
	[Trait("Case", "TC-RESOLVE-020")]
	public async Task ValidateReferencedAsync_ShouldIgnoreTheDirectiveOfTheSchema()
	{
		SchemaDictionaryResolver resolver = new(("s.lode", "%schema \"third.lode\"\ntype T: {a: int}"));

		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\"\na: 1", new LodeSchemaOptions { SchemaResolver = resolver }).ConfigureAwait(true);

		Assert.Empty(result.Diagnostics);
		Assert.Equal(["s.lode"], resolver.Asked);
	}

	/// <summary>Nothing of a schema that a document named is shown to that document.</summary>
	/// <param name="schema">The schema, which holds the word that must not appear.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-021")]
	[InlineData("type T: {a: hunter2}")]
	[InlineData("type T: {a: int} hunter2 ???")]
	[InlineData("type T: {a: int = \"hunter2\"}")]
	[InlineData("import \"hunter2.lode\" as x\ntype T: {a: int}")]
	[InlineData("type T: {a: int} where (hunter2 > 1)")]
	[InlineData("type hunter2: int\ntype hunter2: int")]
	public async Task ValidateReferencedAsync_ShouldShowNothingOfTheSchemaInItsDiagnostics(string schema)
	{
		LodeReadResult result = await ValidateAsync("%schema \"s.lode#T\"\na: 1", Options(schema)).ConfigureAwait(true);

		string shown = string.Join(
			"\n",
			result.Diagnostics.Select(static d => FormattableString.Invariant($"{d.Message}|{d.Excerpt}|{d.Path}|{d.Source}")));
		Assert.NotEmpty(result.Diagnostics);
		Assert.DoesNotContain("hunter2", shown, StringComparison.Ordinal);
		Assert.DoesNotContain("private", shown, StringComparison.Ordinal);
	}

	/// <summary>No diagnostic names where a resolver found a schema.</summary>
	/// <param name="reference">The reference.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-RESOLVE-021")]
	[InlineData("secret-dir/blocked.lode")]
	[InlineData("s.lode")]
	public async Task ValidateReferencedAsync_ShouldNameOnlyTheReferenceAsWritten(string reference)
	{
		LodeReadResult result = await ValidateAsync("%schema \"" + reference + "#T\"\na: 1", Options("type T: {a: Nope}")).ConfigureAwait(true);

		LodeDiagnostic fault = Assert.Single(result.Diagnostics);
		Assert.DoesNotContain("private", fault.Source + fault.Message + fault.Excerpt, StringComparison.Ordinal);
	}

	private static LodeSchemaOptions Options(string schema)
		=> new() { SchemaResolver = new SchemaDictionaryResolver(("s.lode", schema)) };

	private static async Task<LodeReadResult> ValidateAsync(string document, LodeSchemaOptions options)
		=> await LodeSchema.ValidateReferencedAsync(Encoding.UTF8.GetBytes(document), options, "data", TestContext.Current.CancellationToken).ConfigureAwait(true);

	private sealed class SilentResolver : ILodeSchemaResolver
	{
		/// <inheritdoc/>
		public async ValueTask<LodeSchemaResolveResult> ResolveAsync(string reference, string? documentSource, int maxBytes, CancellationToken cancellationToken = default)
		{
			// The token is ignored: the resolver stands for one that does not observe cancellation.
			await Task.Delay(Timeout.InfiniteTimeSpan, CancellationToken.None).ConfigureAwait(false);
			return LodeSchemaResolveResult.NotFound;
		}
	}
}
