// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text.Json;

using GoldBull.Lode.Serialization;
using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Conformance;

/// <summary>
/// Runs the conformance corpus through the reader, the compact writer and the JSON converters.
/// </summary>
/// <remarks>
/// <para>
/// The vectors of level <c>core</c> run, those with a registry through the typed binding and the one with a request body
/// with the reader as a request uses it. Those of the schema and expression levels are not for the reader.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CorpusTests
{
	private static readonly string[] _members = ["since", "level", "profile", "options", "diagnostics", "schema", "type", "validate", "schemas", "imports", "hostFunctions", "registry", "requestBody", "convert"];

	/// <summary>Gets the names of the vectors that the reader can run.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Runnable => [.. CorpusVector.All().Where(v => v.SkipReason is null).Select(v => v.Name)];

	/// <summary>Gets the names of the vectors that run and have data.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Successful => [.. CorpusVector.All().Where(v => v.SkipReason is null && File.Exists(v.ExpectedPath) && !v.ToJson && !v.Binds).Select(v => v.Name)];

	/// <summary>Gets the names of all vectors.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Vectors => [.. CorpusVector.All().Select(v => v.Name)];

	/// <summary>A vector gives its expected output byte for byte, or exactly its diagnostics.</summary>
	/// <param name="name">The name of the vector.</param>
	[Theory]
	[Trait("Case", "TC-CORPUS-001")]
	[MemberData(nameof(Runnable))]
	public void Run_ShouldGiveTheOutputOrTheDiagnosticsOfAVector(string name)
	{
		// Arrange
		CorpusVector vector = CorpusVector.Load(name);
		IReadOnlyList<(string Code, int Line, int Column, string? Source)> expected = vector.Diagnostics();

		// Act
		(IReadOnlyList<LodeDiagnostic> diagnostics, string? output) = Run(vector);

		// Assert
		Assert.Equal(expected, [.. diagnostics.Select(d => (d.Code, d.Line, d.Column, d.Source))]);
		AssertOutput(vector, output);
	}

	private static void AssertOutput(CorpusVector vector, string? output)
	{
		if (File.Exists(vector.ExpectedJsonPath))
		{
			Assert.True(output is not null && JsonInput.SameValue(File.ReadAllText(vector.ExpectedJsonPath), output), output);
		}
		else
		{
			Assert.Equal(File.Exists(vector.ExpectedPath) ? File.ReadAllText(vector.ExpectedPath) : null, output);
		}
	}

	/// <summary>The pretty text of a vector reads back as the same data and is written the same again.</summary>
	/// <param name="name">The name of the vector.</param>
	[Theory]
	[Trait("Case", "TC-CORPUS-001")]
	[MemberData(nameof(Successful))]
	public void TryWrite_ShouldGiveTextThatReadsBackAsTheDataOfAVector(string name)
	{
		// Arrange
		CorpusVector vector = CorpusVector.Load(name);
		LodeNode document = Assert.IsType<LodeNode>(ReadData(vector).Document, exactMatch: false);

		// Act
		string written = LodeOutput.Write(document);
		LodeNode again = LodeInput.Read(written).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(document), LodeNotation.Of(again));
		Assert.Equal(written, LodeOutput.Write(again));
	}

	/// <summary>The program type of the vectors with a registry binds the records that it names.</summary>
	/// <remarks>
	/// <para>
	/// Every such vector fails, so this shows that they do not fail because nothing binds.
	/// </para>
	/// </remarks>
	/// <param name="document">The document.</param>
	/// <param name="expected">The text of the bound record.</param>
	[Theory]
	[Trait("Case", "TC-CORPUS-001")]
	[InlineData("@Circle({ r: 2.5 })", "Circle { R = 2.5 }")]
	[InlineData("@Rect({ w: 1.5; h: 2 })", "Rect { W = 1.5, H = 2 }")]
	public void Deserialize_ShouldBindTheRecordsOfTheRegistry(string document, string expected)
	{
		// Act
		LodeDeserializeResult<Shape> result = LodeSerializer.Deserialize<Shape>(Encoding.UTF8.GetBytes(document), new CorpusRegistry());

		// Assert
		Assert.Empty(result.Diagnostics);
		Assert.Equal(expected, string.Create(CultureInfo.InvariantCulture, $"{result.Value}"));
	}

	private static LodeReadResult ReadData(CorpusVector vector)
		=> vector.FromJson
			? LodeInput.Attempt(() => JsonToLode.Read(vector.Input, vector.Options().Limits))
			: LodeInput.Read(vector.Input, vector.Options).Result;

	// The diagnostics of the operation of a vector and its output: JSON, or the compact form of the data.
	private static (IReadOnlyList<LodeDiagnostic> Diagnostics, string? Output) Run(CorpusVector vector)
	{
		if (vector.Binds)
		{
			// The context holds the base type and the records that the descriptions name.
			Assert.Equal("Shape", vector.Description.GetProperty("registry").GetProperty("type").GetString());
			LodeDeserializeResult<Shape> bound = LodeSerializer.Deserialize<Shape>(vector.Input, new CorpusRegistry());
			return (bound.Diagnostics, bound.Value?.ToString());
		}

		if (vector.ToJson)
		{
			ArrayBufferWriter<byte> json = new();
			IReadOnlyList<LodeDiagnostic> converted = LodeInput.Attempt(() => LodeToJson.Convert(vector.Input, json, vector.Options()));
			return (converted, json.WrittenCount == 0 ? null : Encoding.UTF8.GetString(json.WrittenSpan));
		}

		LodeReadResult result = ReadData(vector);
		return (result.Diagnostics, result.Document is null ? null : CanonicalOutput.Compact(result.Document));
	}

	/// <summary>Every limit that a description gives applies, not only the last one.</summary>
	[Fact]
	[Trait("Case", "TC-CORPUS-003")]
	public void Options_ShouldKeepEveryLimitOfADescription()
	{
		// Arrange
		using JsonDocument document = JsonDocument.Parse("{\"options\":{\"MaxDepth\":2,\"MaxNodes\":3}}");
		CorpusVector vector = new("two-limits", document.RootElement);

		// Act
		LodeLimits? limits = vector.Options().Limits;

		// Assert
		Assert.Equal((2, 3), (limits?.MaxDepth, limits?.MaxNodes));
	}

	/// <summary>A description has the known members, and a vector with an error expects no output.</summary>
	/// <param name="name">The name of the vector.</param>
	[Theory]
	[Trait("Case", "TC-CORPUS-003")]
	[MemberData(nameof(Vectors))]
	public void Description_ShouldBeWellFormed(string name)
	{
		// Arrange
		CorpusVector vector = CorpusVector.Load(name);

		// Act
		string[] unknown = [.. vector.Description.EnumerateObject().Select(p => p.Name).Except(_members)];
		bool fails = vector.Diagnostics().Any(d => DiagnosticFactory.Describe(d.Code).Severity == LodeDiagnosticSeverity.Error);
		bool hasOutput = File.Exists(vector.ExpectedPath) || File.Exists(Path.ChangeExtension(vector.ExpectedPath, ".json"));

		// Assert
		Assert.Empty(unknown);
		Assert.Matches("^[0-9]+\\.[0-9]+$", vector.Description.GetProperty("since").GetString());
		Assert.Contains(vector.Description.GetProperty("level").GetString(), (string[])["core", "schema", "expressions"]);
		Assert.False(fails && hasOutput);
	}
}
