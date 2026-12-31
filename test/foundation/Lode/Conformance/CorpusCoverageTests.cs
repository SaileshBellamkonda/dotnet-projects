// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Lode.Testing;

namespace GoldBull.Lode.Conformance;

/// <summary>
/// Makes sure that no vector of the conformance corpus is left out unseen.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CorpusCoverageTests
{
	/// <summary>Every vector of level core is run.</summary>
	/// <remarks>
	/// <para>
	/// The vectors of level <c>expressions</c> run in the tests of the expression library, and the library has no schema
	/// engine yet for those of level <c>schema</c>.
	/// </para>
	/// </remarks>
	[Fact]
	[Trait("Case", "TC-CORPUS-002")]
	public void Corpus_ShouldRunEveryVectorOfTheCoreLevel()
	{
		// Act
		string[] skipped = [.. CorpusVector.All()
			.Where(v => v.SkipReason is not null && v.Description.GetProperty("level").GetString() == "core")
			.Select(v => v.Name)];

		// Assert
		Assert.Empty(skipped);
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
				["run"] = 163,
				["level expressions"] = 42,
				["level schema"] = 27,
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
		Assert.NotEmpty(vectors);
	}
}
