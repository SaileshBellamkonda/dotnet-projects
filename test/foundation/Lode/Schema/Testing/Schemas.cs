// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions;
using GoldBull.Lode.Model;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Writing;

namespace GoldBull.Lode.Schema.Testing;

/// <summary>
/// Loads schemas and validates documents for the tests.
/// </summary>
internal static class Schemas
{
	// The indentation inside the schema, which a source indented with tabs cannot write as it is.
	private const string INDENT = "  ";

	/// <summary>The schema of the first section of the chapter on schemas.</summary>
	public const string CONFIG = $$"""
		%lode 1

		type Env: "dev" | "staging" | "prod"

		type Listen: {
		{{INDENT}}host: string = "127.0.0.1"
		{{INDENT}}port: int & 1..65535
		}

		type Config: {
		{{INDENT}}name: string & len(1..64)
		{{INDENT}}env: Env = "dev"
		{{INDENT}}replicas: int & 1..50 = 1
		{{INDENT}}timeout: duration & 1s..5min = 30s
		{{INDENT}}started?: datetime
		{{INDENT}}listen: Listen
		{{INDENT}}tags: list<string & =~"^[a-z-]+$">
		}
		where (env != "prod" || replicas >= 2)
		""";

	/// <summary>Loads a schema.</summary>
	/// <param name="schema">The schema document.</param>
	/// <param name="typeName">The type to validate against.</param>
	/// <param name="limits">The limits, or null for the defaults.</param>
	/// <param name="resolver">What loads imports, or null.</param>
	/// <returns>What loading returned.</returns>
	public static async Task<LodeSchemaLoadResult> LoadAsync(string schema, string typeName = "T", LodeLimits? limits = null, ILodeImportResolver? resolver = null)
		=> await LodeSchema.LoadAsync(
			Encoding.UTF8.GetBytes(schema),
			new LodeSchemaOptions { TypeName = typeName, Limits = limits, ImportResolver = resolver, SourceName = "schema" },
			TestContext.Current.CancellationToken).ConfigureAwait(true);

	/// <summary>Loads a schema that is expected to be valid and validates a document.</summary>
	/// <param name="schema">The schema document.</param>
	/// <param name="document">The document.</param>
	/// <param name="typeName">The type to validate against.</param>
	/// <param name="limits">The limits, or null for the defaults.</param>
	/// <returns>What validation returned.</returns>
	public static async Task<LodeReadResult> ValidateAsync(string schema, string document, string typeName = "T", LodeLimits? limits = null)
	{
		LodeSchemaLoadResult loaded = await LoadAsync(schema, typeName, limits).ConfigureAwait(true);
		Assert.Empty(loaded.Diagnostics);
		LodeSchema built = Assert.IsType<LodeSchema>(loaded.Schema);
		return await built.ValidateAsync(Encoding.UTF8.GetBytes(document), null, TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	/// <summary>Gets the code and position of each diagnostic.</summary>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <returns>Text such as <c>GBLD0501@1:4</c>.</returns>
	public static string[] Where(IReadOnlyList<LodeDiagnostic> diagnostics)
		=> [.. diagnostics.Select(d => FormattableString.Invariant($"{d.Code}@{d.Line}:{d.Column}"))];

	/// <summary>Gets the codes of the diagnostics.</summary>
	/// <param name="diagnostics">The diagnostics.</param>
	/// <returns>The codes, in order.</returns>
	public static string[] Codes(IReadOnlyList<LodeDiagnostic> diagnostics)
		=> [.. diagnostics.Select(d => d.Code)];

	/// <summary>Writes a value in the compact form.</summary>
	/// <param name="value">The value, or null.</param>
	/// <returns>The text, or null for no value.</returns>
	public static string? Compact(LodeNode? value)
	{
		if (value is null)
		{
			return null;
		}

		ArrayBufferWriter<byte> output = new();
		Assert.True(new CompactWriter(output, sorted: false).TryWrite(value, out _));
		return Encoding.UTF8.GetString(output.WrittenSpan);
	}
}
