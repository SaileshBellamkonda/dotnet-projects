// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// Seeded random tests of the laws of <see cref="StructuredDiff"/> and <see cref="StructuredSnapshot"/> over 1,000 trees each: identity, symmetry,
/// idempotent exclusion, patch application, pointers that resolve, and the equivalence of equal hashes and an empty diff. The second tree of a pair is derived
/// from the first by a few random edits (or none, or a shuffle), so the pairs are neither all equal nor all different.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property tests reproducible; nothing here is security related.")]
public sealed class StructuredDiffLawTests
{
	private const int ITERATIONS = 1000;

	private const int BASE_SEED = 20261103;

	private static readonly LawConfiguration[] _configurations =
	[
		new("positional", new StructuredDiffOptions(), ShuffleLists: false),
		new("exclude-keys", new StructuredDiffOptions { ExcludeKeys = ["a", "k1"] }, ShuffleLists: false),
		new("exclude-paths", new StructuredDiffOptions { ExcludePaths = ["/**/b", "/rows/*/name", "/id"] }, ShuffleLists: false),
		new("unordered", new StructuredDiffOptions { ListMode = StructuredListMode.Unordered }, ShuffleLists: true),
		new("keyed", new StructuredDiffOptions { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/**"] = ["/id"] } }, ShuffleLists: true),
		new("keyed-composite", new StructuredDiffOptions { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/**"] = ["/id", "/name"] } }, ShuffleLists: true),
		new("keyed-exclude", new StructuredDiffOptions { ExcludeKeys = ["A"], KeyPaths = new Dictionary<string, IReadOnlyList<string>> { ["/**"] = ["/id"] } }, ShuffleLists: true),
	];

	private sealed record LawConfiguration(string Name, StructuredDiffOptions Options, bool ShuffleLists)
	{
		public bool ListsKeepTheirOrder => Options.ListMode == StructuredListMode.Positional && Options.KeyPaths is null;

		// A keyed list still pairs its unkeyed rows by position, so shuffling its elements is not a change of meaning; only a list without key entries that is unordered ignores the order of all its elements.
		public bool ListsIgnoreOrder => Options.ListMode == StructuredListMode.Unordered && Options.KeyPaths is null;

		public JsonNode? Prune(JsonNode? tree) => StructuredTestTrees.Prune(tree, Options.ExcludeKeys ?? [], Options.ExcludePaths ?? []);
	}

	private readonly record struct Pair(int Seed, LawConfiguration Configuration, JsonNode? Old, JsonNode? New)
	{
		public string Context => $"seed {Seed}, configuration {Configuration.Name}, old {Old?.ToJsonString() ?? "null"}, new {New?.ToJsonString() ?? "null"}";
	}

	private static IEnumerable<Pair> Pairs()
	{
		for (int iteration = 0; iteration < ITERATIONS; iteration++)
		{
			int seed = BASE_SEED + iteration;
			LawConfiguration configuration = _configurations[iteration % _configurations.Length];
			Random random = new(seed);
			JsonNode? first = GenerateContainer(random);
			JsonNode? second = StructuredTestTrees.Mutate(random, first, configuration.ShuffleLists);
			yield return new Pair(seed, configuration, first, second);
		}
	}

	private static JsonNode? GenerateContainer(Random random)
	{
		for (int attempt = 0; attempt < 20; attempt++)
		{
			JsonNode? tree = StructuredTestTrees.Generate(random);
			if (tree is JsonObject or JsonArray)
			{
				return tree;
			}
		}

		return new JsonArray { StructuredTestTrees.Generate(random, 1), StructuredTestTrees.Generate(random, 1) };
	}

	private static string Describe(StructuredDiffResult result) =>
		string.Join('\n', result.Changes.Select(static change => $"{change.Kind}|{change.OldPath}|{change.NewPath}|{change.RowKey}|{change.OldValue?.ToJsonString()}|{change.NewValue?.ToJsonString()}"));

	/// <summary>
	/// Verifies that the pairs are a fair sample: a good share is equal and a good share is not, so the laws below are not vacuous.
	/// </summary>
	[Fact]
	public void Pairs_AreNeitherAllEqualNorAllDifferent()
	{
		// Arrange & Act
		int equal = 0;
		int different = 0;
		foreach (Pair pair in Pairs())
		{
			if (StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options).AreEqual)
			{
				equal++;
			}
			else
			{
				different++;
			}
		}

		// Assert
		Assert.True(equal >= 150, $"equal pairs: {equal}");
		Assert.True(different >= 400, $"different pairs: {different}");
	}

	/// <summary>
	/// Verifies the identity law: a tree equals its clone and its shuffled copy, and the result is exactly empty.
	/// </summary>
	[Fact]
	public void Compare_WithATreeAndItsCloneOrShuffle_IsEqual()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange
			Random random = new(pair.Seed);
			JsonNode? clone = pair.Old?.DeepClone();
			JsonNode? shuffled = StructuredTestTrees.Shuffle(pair.Old, random, pair.Configuration.ListsIgnoreOrder);

			// Act
			StructuredDiffResult withClone = StructuredDiff.Compare(pair.Old, clone, pair.Configuration.Options);
			StructuredDiffResult withShuffle = StructuredDiff.Compare(pair.Old, shuffled, pair.Configuration.Options);

			// Assert
			Assert.True(withClone.AreEqual && withClone.Changes.Count == 0, pair.Context);
			Assert.True(withShuffle.AreEqual && withShuffle.Changes.Count == 0, $"{pair.Context}, shuffled {shuffled?.ToJsonString()}");
		}
	}

	/// <summary>
	/// Verifies that a table of keyed rows with distinct keys means the same in any row order, for the comparison and for the snapshot, whatever the rows hold.
	/// </summary>
	[Fact]
	public void Compare_WithKeyedRowsInAnotherOrder_IsEqual()
	{
		StructuredDiffOptions options = new() { KeyPaths = new Dictionary<string, IReadOnlyList<string>> { [string.Empty] = ["/id"] } };
		for (int iteration = 0; iteration < ITERATIONS; iteration++)
		{
			// Arrange
			Random random = new(BASE_SEED + iteration);
			JsonArray table = [];
			int rows = random.Next(0, 9);
			for (int row = 0; row < rows; row++)
			{
				JsonNode? content = StructuredTestTrees.Generate(random, 1);
				JsonObject item = content as JsonObject ?? [];
				item["id"] = row;
				table.Add(item);
			}

			JsonNode? shuffled = new JsonArray([.. table.OrderBy(_ => random.Next()).Select(static item => item!.DeepClone())]);

			// Act
			StructuredDiffResult result = StructuredDiff.Compare(table, shuffled, options);
			StructuredSnapshot first = StructuredSnapshot.Create(table, options);
			StructuredSnapshot second = StructuredSnapshot.Create(shuffled, options);

			// Assert
			string what = $"seed {BASE_SEED + iteration}, table {table.ToJsonString()}, shuffled {shuffled.ToJsonString()}";
			Assert.True(result.AreEqual, what);
			Assert.True(first.Sha256 == second.Sha256, what);
		}
	}

	/// <summary>
	/// Verifies the symmetry law: the added and removed counts swap and the changed count stays when the documents swap, and the counts agree with the list of changes.
	/// </summary>
	[Fact]
	public void Compare_WithSwappedDocuments_SwapsAddedAndRemoved()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange & Act
			StructuredDiffResult forward = StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options);
			StructuredDiffResult backward = StructuredDiff.Compare(pair.New, pair.Old, pair.Configuration.Options);

			// Assert
			Assert.False(forward.IsTruncated || backward.IsTruncated, pair.Context);
			Assert.True(forward.AddedCount == backward.RemovedCount, pair.Context);
			Assert.True(forward.RemovedCount == backward.AddedCount, pair.Context);
			Assert.True(forward.ChangedCount == backward.ChangedCount, pair.Context);
			Assert.True(forward.AreEqual == backward.AreEqual, pair.Context);
			Assert.True(forward.AddedCount + forward.RemovedCount + forward.ChangedCount == forward.Changes.Count, pair.Context);
			Assert.True(forward.AreEqual == (forward.Changes.Count == 0), pair.Context);
		}
	}

	/// <summary>
	/// Verifies the law of idempotent exclusion: comparing the trees after the exclusions were applied gives the very same result as comparing the originals, and a tree equals its excluded form.
	/// </summary>
	[Fact]
	public void Compare_WithTheExclusionsAppliedBeforehand_GivesTheSameResult()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange
			JsonNode? prunedOld = pair.Configuration.Prune(pair.Old);
			JsonNode? prunedNew = pair.Configuration.Prune(pair.New);

			// Act
			StructuredDiffResult direct = StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options);
			StructuredDiffResult beforehand = StructuredDiff.Compare(prunedOld, prunedNew, pair.Configuration.Options);
			StructuredDiffResult selfComparison = StructuredDiff.Compare(pair.Old, prunedOld, pair.Configuration.Options);

			// Assert
			Assert.True(Describe(direct) == Describe(beforehand), pair.Context);
			Assert.True(selfComparison.AreEqual, pair.Context);
		}
	}

	/// <summary>
	/// Verifies that the result is deterministic and that every pointer of a change resolves in its own document, in the excluded form, to the value the change reports.
	/// </summary>
	[Fact]
	public void Compare_WithAnyPair_ReturnsPointersThatResolveToTheReportedValues()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange
			JsonNode? prunedOld = pair.Configuration.Prune(pair.Old);
			JsonNode? prunedNew = pair.Configuration.Prune(pair.New);

			// Act
			StructuredDiffResult result = StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options);
			StructuredDiffResult again = StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options);

			// Assert
			Assert.True(Describe(result) == Describe(again), pair.Context);
			foreach (StructuredChange change in result.Changes)
			{
				string what = $"{pair.Context}, change {change.Kind} {change.OldPath} {change.NewPath}";
				if (change.Kind != StructuredChangeKind.Added)
				{
					Assert.True(StructuredTestTrees.TryResolve(prunedOld, change.OldPath!, out JsonNode? oldNode), what);
					Assert.True(StructuredTestTrees.TreeEquals(oldNode, change.OldValue), what);
				}
				else
				{
					Assert.True(change.OldPath is null && change.OldValue is null, what);
				}

				if (change.Kind != StructuredChangeKind.Removed)
				{
					Assert.True(StructuredTestTrees.TryResolve(prunedNew, change.NewPath!, out JsonNode? newNode), what);
					Assert.True(StructuredTestTrees.TreeEquals(newNode, change.NewValue), what);
				}
				else
				{
					Assert.True(change.NewPath is null && change.NewValue is null, what);
				}
			}
		}
	}

	/// <summary>
	/// Verifies the patch law: applying the patch to the old tree (after the exclusions) gives the new tree when the lists keep their order, and a tree equal to it under the same options when the
	/// lists are unordered or keyed, where the matched rows keep their old order (the documented limit).
	/// </summary>
	[Fact]
	public void ToJsonPatch_AppliedToTheOldTree_GivesTheNewTree()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange
			StructuredDiffResult result = StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options);
			JsonNode? prunedOld = pair.Configuration.Prune(pair.Old);
			JsonNode? prunedNew = pair.Configuration.Prune(pair.New);

			// Act
			JsonNode? applied = StructuredTestTrees.ApplyPatch(prunedOld, result.ToJsonPatch());

			// Assert
			string what = $"{pair.Context}, patch {result.ToJsonPatch().ToJsonString()}, applied {applied?.ToJsonString() ?? "null"}";
			if (pair.Configuration.ListsKeepTheirOrder)
			{
				Assert.True(StructuredTestTrees.TreeEquals(prunedNew, applied), what);
			}

			Assert.True(StructuredDiff.Compare(applied, pair.New, pair.Configuration.Options).AreEqual, what);
		}
	}

	/// <summary>
	/// Verifies that the result owns its values: changing both documents afterwards does not change the reported values, and the call does not change the documents.
	/// </summary>
	[Fact]
	public void Compare_WithDocumentsChangedAfterwards_KeepsItsValues()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange
			string oldText = pair.Old?.ToJsonString() ?? "null";
			string newText = pair.New?.ToJsonString() ?? "null";

			// Act
			StructuredDiffResult result = StructuredDiff.Compare(pair.Old, pair.New, pair.Configuration.Options);
			string oldAfterCall = pair.Old?.ToJsonString() ?? "null";
			string newAfterCall = pair.New?.ToJsonString() ?? "null";
			string before = Describe(result);
			string patchBefore = result.ToJsonPatch().ToJsonString();
			Disturb(pair.Old);
			Disturb(pair.New);

			// Assert
			Assert.True(oldText == oldAfterCall && newText == newAfterCall, pair.Context);
			Assert.True(before == Describe(result), pair.Context);
			Assert.True(patchBefore == result.ToJsonPatch().ToJsonString(), pair.Context);
		}
	}

	private static void Disturb(JsonNode? tree)
	{
		switch (tree)
		{
			case JsonObject obj:
				obj["disturbed"] = "yes";
				foreach (KeyValuePair<string, JsonNode?> member in obj.ToArray())
				{
					Disturb(member.Value);
				}

				break;
			case JsonArray array:
				array.Add("disturbed");
				foreach (JsonNode? item in array.ToArray())
				{
					Disturb(item);
				}

				break;
			default:
				break;
		}
	}

	/// <summary>
	/// Verifies the snapshot laws: equal trees (also in another member order) hash equal, an unequal pair hashes differently exactly when the diff is not empty, the canonical form re-parsed
	/// means the same and hashes the same, and the version is the current one.
	/// </summary>
	[Fact]
	public void Snapshot_HashesEqualExactlyWhenTheDiffIsEmpty()
	{
		foreach (Pair pair in Pairs())
		{
			// Arrange
			Random random = new(pair.Seed + 1);
			StructuredDiffOptions options = pair.Configuration.Options;

			// Act
			StructuredDiffResult result = StructuredDiff.Compare(pair.Old, pair.New, options);
			StructuredSnapshot first = StructuredSnapshot.Create(pair.Old, options);
			StructuredSnapshot second = StructuredSnapshot.Create(pair.New, options);
			StructuredSnapshot shuffled = StructuredSnapshot.Create(StructuredTestTrees.Shuffle(pair.Old, random, pair.Configuration.ListsIgnoreOrder), options);
			StructuredSnapshot reparsed = StructuredSnapshot.Create(first.ToNode(), options);

			// Assert
			Assert.True(result.AreEqual == (first.Sha256 == second.Sha256), $"{pair.Context}, canonical {first.CanonicalJson} / {second.CanonicalJson}");
			Assert.True(result.AreEqual == (first.CanonicalJson == second.CanonicalJson), pair.Context);
			Assert.True(first.Sha256 == shuffled.Sha256, $"{pair.Context}, canonical {first.CanonicalJson} / {shuffled.CanonicalJson}");
			Assert.True(first.Sha256 == reparsed.Sha256, $"{pair.Context}, canonical {first.CanonicalJson} / {reparsed.CanonicalJson}");
			Assert.True(StructuredDiff.Compare(first.ToNode(), pair.Old, options).AreEqual, pair.Context);
			Assert.Equal(StructuredSnapshot.CURRENT_VERSION, first.Version);
			Assert.Equal(64, first.Sha256.Length);
		}
	}
}
