// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Json.Logic.Internal;

namespace GoldBull.Json.Logic.TextOperators;

/// <summary>
/// Tests that the text transforms reuse the regular expressions of a cache and that the cache stays bounded.
/// </summary>
/// <remarks>
/// The static transforms share the cache of <see cref="JsonLogicEngine.Default"/> with every test that runs at the same time, and any of
/// them may fill or empty it, so only a cache that a test owns is counted or compared here; the shared one is asserted on for what holds
/// however it is used.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RegexCacheTests
{
	private const string TEXT = "code E42 and code E7";

	[Fact]
	public void Transforms_ShouldBuildOneRegexForOnePattern()
	{
		RegexCache cache = new();
		string pattern = "E(\\d+)";
		Assert.False(cache.TryGet(pattern, null, out _));

		Assert.Equal("42", TextTransforms.Extract(TEXT, pattern, null, null, cache));
		Assert.True(cache.TryGet(pattern, null, out Regex? first));
		Assert.Equal(["42", "7"], TextTransforms.ExtractAll(TEXT, pattern, null, null, cache));

		Assert.True(cache.TryGet(pattern, null, out Regex? second));
		Assert.Same(first, second);
		Assert.Equal(1, cache.Count);
	}

	[Fact]
	public void Transforms_ShouldKeepOptionsApart()
	{
		RegexCache cache = new();
		string pattern = "e(\\d+)";

		Assert.Equal("42", TextTransforms.Extract(TEXT, pattern, null, null, cache));
		Assert.Null(TextTransforms.Extract(TEXT, pattern, null, "None", cache));

		Assert.True(cache.TryGet(pattern, null, out Regex? ignoringCase));
		Assert.True(cache.TryGet(pattern, "None", out Regex? exact));
		Assert.NotSame(ignoringCase, exact);
		Assert.Equal(2, cache.Count);
	}

	[Fact]
	public void StaticTransforms_ShouldStayCorrectAndBoundedForManyPatterns()
	{
		for (int index = 0; index < RegexCache.CAPACITY + 44; index++)
		{
			string pattern = $"{Guid.NewGuid():N}|code E(\\d{{{index % 2 + 1}}})";
			Assert.Equal(index % 2 == 0 ? "4" : "42", JsonLogicTextTransforms.Extract(TEXT, pattern));
			Assert.True(JsonLogicEngine.Default.Regexes.Count <= RegexCache.CAPACITY);
		}
	}

	[Fact]
	public void Cache_ShouldKeepTheNewestPatternAfterItEmptiesItself()
	{
		RegexCache cache = new();
		string last = string.Empty;
		for (int index = 0; index < RegexCache.CAPACITY + 44; index++)
		{
			last = $"(E7)|x{index}";
			Assert.Equal("E7", TextTransforms.Extract("E7", last, null, null, cache));
		}

		Assert.True(cache.TryGet(last, null, out _));
	}

	[Fact]
	public async Task Cache_ShouldNeverHoldMoreThanItsCapacity_WhenManyThreadsFillIt()
	{
		RegexCache cache = new();
		int highest = 0;

		await Task.WhenAll(Enumerable.Range(0, 8).Select(thread => Task.Run(
			() =>
			{
				for (int index = 0; index < RegexCache.CAPACITY * 3; index++)
				{
					Assert.Equal("E7", TextTransforms.Extract("E7", $"(E7)|x{thread}_{index}", null, null, cache));
					int count = cache.Count;
					int seen;
					do
					{
						seen = Volatile.Read(ref highest);
					}
					while (count > seen && Interlocked.CompareExchange(ref highest, count, seen) != seen);
				}
			},
			TestContext.Current.CancellationToken)));

		Assert.True(highest <= RegexCache.CAPACITY, $"The cache held {highest} expressions.");
	}

	[Fact]
	public void Cache_ShouldNeverHoldMoreThanItsCapacity()
	{
		RegexCache cache = new();
		for (int index = 0; index < RegexCache.CAPACITY * 3; index++)
		{
			Assert.Equal("E7", TextTransforms.Extract("E7", $"(E7)|x{index}", null, null, cache));
			Assert.True(cache.Count <= RegexCache.CAPACITY);
		}
	}
}
