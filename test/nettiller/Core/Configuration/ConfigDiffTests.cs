// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Unit tests for <see cref="ConfigDiff"/>: equality, hunks, context, ignore patterns, the size guard, and a property test
/// against a dynamic-programming longest common subsequence.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "Seeded pseudo-random data makes the property tests reproducible; nothing here is security related.")]
public sealed class ConfigDiffTests
{
	private static string Join(params ReadOnlySpan<string> lines) => string.Join('\n', lines) + "\n";

	#region Equality

	/// <summary>
	/// Verifies that empty and null texts are equal to each other.
	/// </summary>
	[Theory]
	[InlineData(null, null)]
	[InlineData("", "")]
	[InlineData(null, "")]
	public void Compare_WithEmptyTexts_ReturnsEqual(string? oldText, string? newText)
	{
		// Arrange & Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText);

		// Assert
		Assert.True(result.AreEqual);
		Assert.False(result.TooLarge);
		Assert.Empty(result.Hunks);
		Assert.Equal(string.Empty, result.ToUnifiedDiff());
	}

	/// <summary>
	/// Verifies that identical texts are equal, also when they differ only in the line terminators.
	/// </summary>
	[Fact]
	public void Compare_WithIdenticalTextsAndDifferentTerminators_ReturnsEqual()
	{
		// Arrange & Act
		ConfigDiffResult result = ConfigDiff.Compare("a\r\nb\r\nc\r\n", "a\nb\nc");

		// Assert
		Assert.True(result.AreEqual);
	}

	#endregion

	#region Hunks

	/// <summary>
	/// Verifies a single replaced line: the removal precedes the addition and the counts and numbers follow the unified diff convention.
	/// </summary>
	[Fact]
	public void Compare_WithOneChangedLine_ReturnsOneHunkWithContext()
	{
		// Arrange
		string oldText = Join("a", "b", "c", "d", "e", "f", "g");
		string newText = Join("a", "b", "c", "X", "e", "f", "g");

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText);

		// Assert
		Assert.False(result.AreEqual);
		Assert.Equal(1, result.AddedCount);
		Assert.Equal(1, result.RemovedCount);
		ConfigDiffHunk hunk = Assert.Single(result.Hunks);
		Assert.Equal((1, 7, 1, 7), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
		Assert.Equal(
			"--- a\n+++ b\n@@ -1,7 +1,7 @@\n a\n b\n c\n-d\n+X\n e\n f\n g\n",
			result.ToUnifiedDiff());
	}

	/// <summary>
	/// Verifies that line numbers on hunk lines are the original 1-based numbers.
	/// </summary>
	[Fact]
	public void Compare_WithAChange_ReportsOriginalLineNumbers()
	{
		// Arrange
		string oldText = Join("a", "b", "c");
		string newText = Join("a", "b", "c", "d");

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText, new ConfigDiffOptions { ContextLines = 1 });

		// Assert
		ConfigDiffHunk hunk = Assert.Single(result.Hunks);
		Assert.Equal(
			[
				new ConfigDiffLine(ConfigDiffLineKind.Context, "c", 3, 3),
				new ConfigDiffLine(ConfigDiffLineKind.Added, "d", null, 4),
			],
			hunk.Lines);
		Assert.Equal((3, 1, 3, 2), (hunk.OldStart, hunk.OldCount, hunk.NewStart, hunk.NewCount));
	}

	/// <summary>
	/// Verifies pure additions to and removals from empty text.
	/// </summary>
	[Fact]
	public void Compare_WithEmptySide_ReturnsAllAddedOrAllRemoved()
	{
		// Arrange & Act
		ConfigDiffResult added = ConfigDiff.Compare(string.Empty, Join("a", "b"));
		ConfigDiffResult removed = ConfigDiff.Compare(Join("a", "b"), null);

		// Assert
		Assert.Equal(2, added.AddedCount);
		Assert.Equal(0, added.RemovedCount);
		Assert.Equal("--- a\n+++ b\n@@ -0,0 +1,2 @@\n+a\n+b\n", added.ToUnifiedDiff());
		Assert.Equal(0, removed.AddedCount);
		Assert.Equal(2, removed.RemovedCount);
		Assert.Equal("--- a\n+++ b\n@@ -1,2 +0,0 @@\n-a\n-b\n", removed.ToUnifiedDiff());
	}

	/// <summary>
	/// Verifies that two changes far apart give two hunks and two changes close together give one.
	/// </summary>
	[Fact]
	public void Compare_WithFarAndNearChanges_MergesHunksByContext()
	{
		// Arrange
		string[] oldLines = [.. Enumerable.Range(1, 30).Select(static i => $"line {i}")];
		string[] newLines = [.. oldLines];
		newLines[2] = "changed 3";
		newLines[4] = "changed 5";
		newLines[25] = "changed 26";

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(Join(oldLines), Join(newLines));

		// Assert
		Assert.Equal(2, result.Hunks.Count);
		Assert.Equal(3, result.AddedCount);
		Assert.Equal(3, result.RemovedCount);
		Assert.Equal(1, result.Hunks[0].OldStart);
		Assert.Equal(23, result.Hunks[1].OldStart);
	}

	/// <summary>
	/// Verifies that zero context lines show only the changes and keep separate hunks separate.
	/// </summary>
	[Fact]
	public void Compare_WithZeroContext_ShowsOnlyChanges()
	{
		// Arrange
		string oldText = Join("a", "b", "c", "d", "e");
		string newText = Join("a", "X", "c", "d", "Y");

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText, new ConfigDiffOptions { ContextLines = 0 });

		// Assert
		Assert.Equal(2, result.Hunks.Count);
		Assert.Equal("--- a\n+++ b\n@@ -2,1 +2,1 @@\n-b\n+X\n@@ -5,1 +5,1 @@\n-e\n+Y\n", result.ToUnifiedDiff());
	}

	/// <summary>
	/// Verifies custom labels in the unified diff headers.
	/// </summary>
	[Fact]
	public void ToUnifiedDiff_WithLabels_UsesThemInTheHeaders()
	{
		// Arrange
		ConfigDiffResult result = ConfigDiff.Compare("a\n", "b\n");

		// Act
		string text = result.ToUnifiedDiff("running@10:00", "running@11:00");

		// Assert
		Assert.StartsWith("--- running@10:00\n+++ running@11:00\n", text, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the output is deterministic.
	/// </summary>
	[Fact]
	public void Compare_CalledTwice_ReturnsTheSameOutput()
	{
		// Arrange
		string oldText = Join("a", "b", "a", "b", "c", "d");
		string newText = Join("b", "a", "b", "d", "c", "a");

		// Act
		string first = ConfigDiff.Compare(oldText, newText).ToUnifiedDiff();
		string second = ConfigDiff.Compare(oldText, newText).ToUnifiedDiff();

		// Assert
		Assert.Equal(first, second);
	}

	#endregion

	#region Ignore patterns

	/// <summary>
	/// Verifies that ignored lines take no part in the comparison but numbering still refers to the original texts.
	/// </summary>
	[Fact]
	public void Compare_WithIgnorePatterns_ExcludesMatchingLinesAndKeepsOriginalNumbers()
	{
		// Arrange
		string oldText = Join("! Last change 1", "hostname r1", "ntp clock-period 10", "vlan 10");
		string newText = Join("! Last change 2", "hostname r1", "ntp clock-period 99", "vlan 20");
		ConfigDiffOptions options = new() { IgnorePatterns = ["^!", "^ntp clock-period"] };

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText, options);

		// Assert
		Assert.Equal(1, result.AddedCount);
		Assert.Equal(1, result.RemovedCount);
		ConfigDiffHunk hunk = Assert.Single(result.Hunks);
		Assert.Contains(new ConfigDiffLine(ConfigDiffLineKind.Removed, "vlan 10", 4, null), hunk.Lines);
		Assert.Contains(new ConfigDiffLine(ConfigDiffLineKind.Added, "vlan 20", null, 4), hunk.Lines);
	}

	/// <summary>
	/// Verifies that texts that differ only in ignored lines are equal.
	/// </summary>
	[Fact]
	public void Compare_WithOnlyIgnoredDifferences_ReturnsEqual()
	{
		// Arrange
		ConfigDiffOptions options = new() { IgnorePatterns = ["^!"] };

		// Act
		ConfigDiffResult result = ConfigDiff.Compare("! a\nx\n", "! b\nx\n", options);

		// Assert
		Assert.True(result.AreEqual);
	}

	/// <summary>
	/// Verifies that an invalid ignore pattern and out-of-range options are rejected.
	/// </summary>
	[Fact]
	public void Compare_WithInvalidOptions_Throws()
	{
		// Arrange, Act & Assert
		Assert.Throws<ArgumentException>(() => ConfigDiff.Compare("a", "b", new ConfigDiffOptions { IgnorePatterns = ["(unclosed"] }));
		Assert.Throws<ArgumentException>(() => ConfigDiff.Compare("a", "b", new ConfigDiffOptions { ContextLines = -1 }));
		Assert.Throws<ArgumentException>(() => ConfigDiff.Compare("a", "b", new ConfigDiffOptions { MaxEditDistance = 0 }));
		Assert.Throws<ArgumentException>(() => ConfigDiff.Compare("a", "b", new ConfigDiffOptions { MaxLines = 0 }));
	}

	/// <summary>
	/// Verifies the upper bound of <see cref="ConfigDiffOptions.MaxEditDistance"/>: the search keeps a snapshot per edit it tries, so its memory grows with the square of the
	/// distance, and an unbounded value let two large unrelated configurations exhaust the memory of the process. The bound itself is accepted.
	/// </summary>
	[Fact]
	public void Compare_WithAnEditDistanceAboveTheSupportedBound_Throws()
	{
		// Arrange
		int bound = ConfigDiffOptions.MAX_SUPPORTED_EDIT_DISTANCE;

		// Act
		ArgumentException above = Assert.Throws<ArgumentException>(() => ConfigDiff.Compare("a", "b", new ConfigDiffOptions { MaxEditDistance = bound + 1 }));
		ArgumentException unbounded = Assert.Throws<ArgumentException>(() => ConfigDiff.Compare("a", "b", new ConfigDiffOptions { MaxEditDistance = int.MaxValue }));
		ConfigDiffResult atBound = ConfigDiff.Compare("a", "b", new ConfigDiffOptions { MaxEditDistance = bound });

		// Assert
		Assert.Contains("MaxEditDistance", above.Message, StringComparison.Ordinal);
		Assert.Contains("MaxEditDistance", unbounded.Message, StringComparison.Ordinal);
		Assert.Equal(1, atBound.AddedCount);
		Assert.Equal(1, atBound.RemovedCount);
		Assert.Equal(5_000, bound);
	}

	#endregion

	#region Size guard

	/// <summary>
	/// Verifies that inputs above the line limit give a summary instead of a diff.
	/// </summary>
	[Fact]
	public void Compare_WithMoreLinesThanTheLimit_ReturnsTooLargeSummary()
	{
		// Arrange
		string oldText = Join([.. Enumerable.Range(0, 50).Select(static i => $"l{i}")]);
		string newText = Join([.. Enumerable.Range(10, 50).Select(static i => $"l{i}")]);

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText, new ConfigDiffOptions { MaxLines = 40 });

		// Assert
		Assert.True(result.TooLarge);
		Assert.False(result.AreEqual);
		Assert.Empty(result.Hunks);
		Assert.Equal(10, result.AddedCount);
		Assert.Equal(10, result.RemovedCount);
		Assert.Equal("# diff too large to compute: +10 -10 lines differ\n", result.ToUnifiedDiff());
	}

	/// <summary>
	/// Verifies that an edit script beyond the distance limit gives a summary instead of a diff.
	/// </summary>
	[Fact]
	public void Compare_WithMoreEditsThanTheLimit_ReturnsTooLargeSummary()
	{
		// Arrange
		string oldText = Join([.. Enumerable.Range(0, 100).Select(static i => $"old {i}")]);
		string newText = Join([.. Enumerable.Range(0, 100).Select(static i => $"new {i}")]);

		// Act
		ConfigDiffResult result = ConfigDiff.Compare(oldText, newText, new ConfigDiffOptions { MaxEditDistance = 20 });

		// Assert
		Assert.True(result.TooLarge);
		Assert.Equal(100, result.AddedCount);
		Assert.Equal(100, result.RemovedCount);
	}

	/// <summary>
	/// Verifies that large identical configurations are compared within the time limit of the test (the common prefix is stripped before the diff runs).
	/// </summary>
	[Fact(Timeout = 180_000)]
	[Trait("Category", "Slow")]
	public async Task Compare_WithLargeIdenticalTexts_ReturnsEqualQuickly()
	{
		// Arrange
		string text = Join([.. Enumerable.Range(0, 150_000).Select(static i => $"interface Loopback{i}")]);

		// Act
		ConfigDiffResult result = await Task.Run(() => ConfigDiff.Compare(text, text), TestContext.Current.CancellationToken);

		// Assert
		Assert.True(result.AreEqual);
	}

	/// <summary>
	/// Verifies that a large configuration with a few scattered changes is diffed exactly, within the time limit of the test.
	/// </summary>
	[Fact(Timeout = 180_000)]
	public async Task Compare_WithLargeTextsAndFewChanges_ReturnsTheExactChanges()
	{
		// Arrange
		string[] oldLines = [.. Enumerable.Range(0, 100_000).Select(static i => $"ip route 10.{i / 256 % 256}.{i % 256}.0 255.255.255.0 192.0.2.1")];
		string[] newLines = [.. oldLines];
		newLines[10] = "changed";
		newLines[50_000] = "changed too";
		newLines[99_990] = "changed last";

		// Act
		ConfigDiffResult result = await Task.Run(() => ConfigDiff.Compare(Join(oldLines), Join(newLines)), TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(3, result.AddedCount);
		Assert.Equal(3, result.RemovedCount);
		Assert.Equal(3, result.Hunks.Count);
	}

	#endregion

	#region Property

	/// <summary>
	/// Verifies, over seeded random inputs, that the diff is a valid and minimal edit script: replaying the hunks reproduces
	/// both texts, and the number of edits equals the one implied by a dynamic-programming longest common subsequence.
	/// </summary>
	[Fact]
	public void Compare_WithRandomTexts_ProducesAMinimalValidEditScript()
	{
		// Arrange
		Random random = new(20260925);
		string[] vocabulary = ["a", "b", "c", "d", "e", "!", "interface X", "shutdown"];
		ConfigDiffOptions options = new() { ContextLines = int.MaxValue / 4 };

		for (int iteration = 0; iteration < 300; iteration++)
		{
			string[] oldLines = [.. Enumerable.Range(0, random.Next(0, 25)).Select(_ => vocabulary[random.Next(vocabulary.Length)])];
			string[] newLines = [.. Enumerable.Range(0, random.Next(0, 25)).Select(_ => vocabulary[random.Next(vocabulary.Length)])];

			// Act
			ConfigDiffResult result = ConfigDiff.Compare(oldLines.Length == 0 ? string.Empty : Join(oldLines), newLines.Length == 0 ? string.Empty : Join(newLines), options);

			// Assert
			int lcs = LongestCommonSubsequence(oldLines, newLines);
			string context = $"iteration {iteration}: old=[{string.Join("|", oldLines)}] new=[{string.Join("|", newLines)}] removed={result.RemovedCount} added={result.AddedCount} lcs={lcs}";
			Assert.True(oldLines.Length - lcs == result.RemovedCount, context);
			Assert.True(newLines.Length - lcs == result.AddedCount, context);
			if (oldLines.Length == 0 && newLines.Length == 0)
			{
				Assert.True(result.AreEqual);
				continue;
			}

			if (result.AreEqual)
			{
				Assert.Equal(oldLines, newLines);
				continue;
			}

			ConfigDiffHunk hunk = Assert.Single(result.Hunks);
			Assert.Equal(oldLines, hunk.Lines.Where(static line => line.Kind != ConfigDiffLineKind.Added).Select(static line => line.Text));
			Assert.Equal(newLines, hunk.Lines.Where(static line => line.Kind != ConfigDiffLineKind.Removed).Select(static line => line.Text));
		}
	}

	private static int LongestCommonSubsequence(string[] a, string[] b)
	{
		int[][] table = new int[a.Length + 1][];
		for (int i = 0; i <= a.Length; i++)
		{
			table[i] = new int[b.Length + 1];
		}

		for (int i = 1; i <= a.Length; i++)
		{
			for (int j = 1; j <= b.Length; j++)
			{
				table[i][j] = string.Equals(a[i - 1], b[j - 1], StringComparison.Ordinal)
					? table[i - 1][j - 1] + 1
					: Math.Max(table[i - 1][j], table[i][j - 1]);
			}
		}

		return table[a.Length][b.Length];
	}

	#endregion
}
