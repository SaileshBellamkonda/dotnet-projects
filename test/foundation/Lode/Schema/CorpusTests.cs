// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Json;

using GoldBull.Lode.Diagnostics;
using GoldBull.Lode.Expressions;
using GoldBull.Lode.Reading;
using GoldBull.Lode.Schema.Testing;

namespace GoldBull.Lode.Schema;

/// <summary>
/// Runs the vectors of the conformance corpus at the level of schemas that need no schema resolver.
/// </summary>
/// <remarks>
/// <para>
/// A vector with a <c>schema</c> member is validated; one without a setup member is a document of the full profile,
/// such as a schema document, which is evaluated. One with <c>validate</c> loads the schema that it names.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CorpusTests
{
	private static readonly string _folder = Path.Combine(AppContext.BaseDirectory, "corpus");

	/// <summary>Gets the names of the vectors.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Vectors => [.. Directory.GetFiles(_folder, "*.case.json")
		.Select(path => Path.GetFileName(path)[..^".case.json".Length])
		.Order(StringComparer.Ordinal)
		.Where(Runs)];

	/// <summary>Every vector of the level of schemas runs.</summary>
	[Fact]
	[Trait("Case", "TC-CORPUS-002")]
	public void Vectors_ShouldHoldEveryVectorOfSchemas()
		=> Assert.Equal(27, Vectors.Count);

	/// <summary>A vector gives its expected data byte for byte, or exactly its diagnostics.</summary>
	/// <param name="name">The name of the vector.</param>
	/// <returns>A task.</returns>
	[Theory]
	[Trait("Case", "TC-CORPUS-001")]
	[MemberData(nameof(Vectors))]
	public async Task Run_ShouldGiveTheDataOrTheDiagnosticsOfAVector(string name)
	{
		// Arrange
		JsonElement description = Describe(name);
		byte[] input = await File.ReadAllBytesAsync(Path.Combine(_folder, name + ".input.lode"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string expectedPath = Path.Combine(_folder, name + ".expected.lode");
		string? expected = File.Exists(expectedPath) ? await File.ReadAllTextAsync(expectedPath, TestContext.Current.CancellationToken).ConfigureAwait(true) : null;
		(string, int, int, string?)[] listed = description.TryGetProperty("diagnostics", out JsonElement list)
			? [.. list.EnumerateArray().Select(d => (
				d.GetProperty("code").GetString() ?? string.Empty,
				d.GetProperty("line").GetInt32(),
				d.GetProperty("column").GetInt32(),
				d.TryGetProperty("source", out JsonElement source) ? source.GetString() : null))]
			: [];

		// Act
		LodeReadResult result = await RunAsync(description, input).ConfigureAwait(true);

		// Assert
		Assert.Equal<(string, int, int, string?)>(listed, result.Diagnostics.Select(d => (d.Code, d.Line, d.Column, d.Source)));
		Assert.Equal(expected, Schemas.Compact(result.Document));
	}

	private static JsonElement Describe(string name)
	{
		using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(_folder, name + ".case.json")));
		return document.RootElement.Clone();
	}

	private static bool Runs(string name)
	{
		JsonElement description = Describe(name);
		return description.GetProperty("level").GetString() == "schema";
	}

	private static async Task<LodeReadResult> RunAsync(JsonElement description, byte[] input)
	{
		if (description.TryGetProperty("validate", out _))
		{
			return await ValidateReferencedAsync(description, input).ConfigureAwait(true);
		}

		if (!description.TryGetProperty("schema", out JsonElement file))
		{
			return await LodeEvaluator.EvaluateAsync(input, cancellationToken: TestContext.Current.CancellationToken).ConfigureAwait(true);
		}

		long steps = description.TryGetProperty("options", out JsonElement options)
			? options.GetProperty("MaxValidationSteps").GetInt64()
			: new LodeLimits().MaxValidationSteps;
		string schema = await File.ReadAllTextAsync(Path.Combine(_folder, file.GetString() ?? string.Empty), Encoding.UTF8, TestContext.Current.CancellationToken).ConfigureAwait(true);
		LodeSchemaLoadResult loaded = await Schemas.LoadAsync(
			schema,
			description.GetProperty("type").GetString() ?? string.Empty,
			new LodeLimits { MaxValidationSteps = steps }).ConfigureAwait(true);
		return loaded.Schema is { } built
			? await built.ValidateAsync(input, null, TestContext.Current.CancellationToken).ConfigureAwait(true)
			: new LodeReadResult(null, loaded.Diagnostics);
	}

	// A vector with a schemas member has a resolver that holds those and blocks every other reference.
	private static async Task<LodeReadResult> ValidateReferencedAsync(JsonElement description, byte[] input)
	{
		ILodeSchemaResolver? resolver = null;
		if (description.TryGetProperty("schemas", out JsonElement schemas))
		{
			resolver = new SchemaDictionaryResolver([.. schemas.EnumerateObject()
				.Select(entry => (entry.Name, File.ReadAllText(Path.Combine(_folder, entry.Value.GetString() ?? string.Empty))))]);
		}

		int largest = description.TryGetProperty("options", out JsonElement options)
			? options.GetProperty("MaxSchemaBytes").GetInt32()
			: new LodeLimits().MaxSchemaBytes;
		return await LodeSchema.ValidateReferencedAsync(
			input,
			new LodeSchemaOptions { SchemaResolver = resolver, Limits = new LodeLimits { MaxSchemaBytes = largest } },
			null,
			TestContext.Current.CancellationToken).ConfigureAwait(true);
	}
}
