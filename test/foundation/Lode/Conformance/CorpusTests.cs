// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Conformance;

/// <summary>
/// Runs the conformance corpus through the reader.
/// </summary>
/// <remarks>
/// <para>
/// The vectors of level <c>core</c> and the data profile that need no program setup run. Those of the schema and
/// expression levels, of the full profile, and with a registry, a request body or a conversion need parts of the library
/// that do not exist yet. The expected files hold the compact form, and there is only a pretty writer, so the data of a successful
/// vector is compared with what the reader makes of its expected file, both as values and as pretty text.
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
	public static TheoryData<string> Successful => [.. CorpusVector.All().Where(v => v.SkipReason is null && File.Exists(v.ExpectedPath)).Select(v => v.Name)];

	/// <summary>Gets the names of all vectors.</summary>
	/// <value>The names.</value>
	public static TheoryData<string> Vectors => [.. CorpusVector.All().Select(v => v.Name)];

	/// <summary>Reading a vector gives its data, or exactly its diagnostics.</summary>
	/// <param name="name">The name of the vector.</param>
	[Theory]
	[Trait("Case", "TC-CORPUS-001")]
	[MemberData(nameof(Runnable))]
	public void Read_ShouldGiveTheDataOrTheDiagnosticsOfAVector(string name)
	{
		// Arrange
		CorpusVector vector = CorpusVector.Load(name);
		IReadOnlyList<(string Code, int Line, int Column, string? Source)> expected = vector.Diagnostics();
		bool succeeds = File.Exists(vector.ExpectedPath);

		// Act
		LodeReadOutcome outcome = LodeInput.Read(vector.Input, vector.Options);

		// Assert
		Assert.Equal(expected, [.. outcome.Diagnostics.Select(d => (d.Code, d.Line, d.Column, d.Source))]);
		Assert.Equal(succeeds, outcome.Result.Document is not null);
		if (succeeds)
		{
			LodeNode data = LodeInput.Read(File.ReadAllBytes(vector.ExpectedPath)).AssertRead();
			LodeNode document = Assert.IsAssignableFrom<LodeNode>(outcome.Result.Document);
			Assert.Equal(LodeNotation.Of(data), LodeNotation.Of(document));
			Assert.Equal(LodeOutput.Write(data), LodeOutput.Write(document));
			AssertScalarText(vector, document);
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
		LodeNode document = Assert.IsAssignableFrom<LodeNode>(LodeInput.Read(vector.Input, vector.Options).Result.Document);

		// Act
		string written = LodeOutput.Write(document);
		LodeNode again = LodeInput.Read(written).AssertRead();

		// Assert
		Assert.Equal(LodeNotation.Of(document), LodeNotation.Of(again));
		Assert.Equal(written, LodeOutput.Write(again));
	}

	// The compact and the pretty form of a value without entries or elements differ by the last line ending only.
	private static void AssertScalarText(CorpusVector vector, LodeNode document)
	{
		if (document is not (LodeMap { Entries.Count: > 0 } or LodeList { Items.Count: > 0 } or LodeTagged { Payload: not null }))
		{
			Assert.Equal(File.ReadAllText(vector.ExpectedPath) + "\n", LodeOutput.Write(document));
		}
	}

	/// <summary>The vectors that do not run are these many, each for its reason, so that none drops out unseen.</summary>
	[Fact]
	[Trait("Case", "TC-CORPUS-002")]
	public void Corpus_ShouldSkipOnlyTheVectorsThatNeedMoreThanTheReader()
	{
		// Act
		Dictionary<string, int> counts = CorpusVector.All()
			.GroupBy(v => v.SkipReason ?? "run")
			.ToDictionary(g => g.Key, g => g.Count());

		// Assert
		Assert.Equal(
			new Dictionary<string, int>
			{
				["run"] = 141,
				["level expressions"] = 42,
				["level schema"] = 27,
				["needs JSON conversion"] = 17,
				["needs registry"] = 3,
				["needs convert"] = 1,
				["needs requestBody"] = 1,
			},
			counts);
	}

	/// <summary>Every file of the corpus belongs to a vector, and every vector has an input.</summary>
	[Fact]
	[Trait("Case", "TC-CORPUS-002")]
	public void Corpus_ShouldHoldOnlyFilesOfCompleteVectors()
	{
		// Arrange
		IReadOnlyList<CorpusVector> vectors = CorpusVector.All();
		HashSet<string> names = [.. vectors.Select(v => v.Name)];

		// Act
		string[] strays = [.. Directory.GetFiles(CorpusVector.Folder)
			.Select(path => Path.GetFileName(path))
			.Where(file => file != "FORMAT.txt" && !names.Contains(file.Split('.')[0]))];
		string[] withoutInput = [.. vectors
			.Where(v => !File.Exists(Path.Combine(CorpusVector.Folder, v.Name + ".input.lode"))
				&& !File.Exists(Path.Combine(CorpusVector.Folder, v.Name + ".input.json")))
			.Select(v => v.Name)];

		// Assert
		Assert.Empty(strays);
		Assert.Empty(withoutInput);
		Assert.NotEmpty(Runnable);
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
