// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Values;

/// <summary>Tests of <see cref="ExtractStatistics"/> as a value (sections 3.10 and 8.3).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class ExtractStatisticsTests
{
	/// <summary>The five counters keep the order of the specification.</summary>
	[Fact]
	public void Constructor_FiveCounters_ExposesThemInTheOrderOfTheSpecification()
	{
		// Arrange & Act
		ExtractStatistics statistics = new(1, 2, 3, 4, 5);

		// Assert
		Assert.Equal(1L, statistics.LinesRead);
		Assert.Equal(2L, statistics.LinesUnmatched);
		Assert.Equal(3L, statistics.RuleMatches);
		Assert.Equal(4L, statistics.RecordsEmitted);
		Assert.Equal(5L, statistics.RecordsSuppressed);
	}

	/// <summary>The default statistics are all zero.</summary>
	[Fact]
	public void Default_Statistics_AreAllZero()
	{
		// Arrange & Act
		ExtractStatistics statistics = default;

		// Assert
		Assert.Equal(Stats(0, 0, 0, 0, 0), statistics);
	}

	/// <summary>Statistics have the structural equality of a record struct.</summary>
	[Fact]
	public void Equals_SameCounters_AreEqualAndDifferentCountersAreNot()
	{
		// Act & Assert
		Assert.Equal(Stats(1, 2, 3, 4, 5), Stats(1, 2, 3, 4, 5));
		Assert.Equal(Stats(1, 2, 3, 4, 5).GetHashCode(), Stats(1, 2, 3, 4, 5).GetHashCode());
		Assert.True(Stats(1, 2, 3, 4, 5) == Stats(1, 2, 3, 4, 5));
		Assert.True(Stats(1, 2, 3, 4, 5) != Stats(1, 2, 3, 4, 6));
		Assert.NotEqual(Stats(1, 2, 3, 4, 5), Stats(0, 2, 3, 4, 5));
		Assert.NotEqual(Stats(1, 2, 3, 4, 5), Stats(1, 0, 3, 4, 5));
		Assert.NotEqual(Stats(1, 2, 3, 4, 5), Stats(1, 2, 0, 4, 5));
		Assert.NotEqual(Stats(1, 2, 3, 4, 5), Stats(1, 2, 3, 0, 5));
		Assert.NotEqual(Stats(1, 2, 3, 4, 5), Stats(1, 2, 3, 4, 0));
	}

	/// <summary>The statistics of a result are those of the run, and a with-expression changes one counter.</summary>
	[Fact]
	public void Statistics_OfAResult_AreComparableByValue()
	{
		// Arrange
		TextExtractTemplate template = Compile("textextract 1\nfield A `\\d+`\nstate S\n  match `{{A}}` then emit\n");

		// Act
		ExtractResult first = template.Extract("1\n2\n");
		ExtractResult second = template.Extract("1\n2\n");

		// Assert
		Assert.Equal(first.Statistics, second.Statistics);
		Assert.Equal(Stats(2, 0, 2, 2, 0), first.Statistics);
		Assert.NotEqual(first.Statistics, first.Statistics with { LinesRead = 3 });
		(long read, long unmatched, long matches, long emitted, long suppressed) = first.Statistics;
		Assert.Equal((2L, 0L, 2L, 2L, 0L), (read, unmatched, matches, emitted, suppressed));
	}
}
