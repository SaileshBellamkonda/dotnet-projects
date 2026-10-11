// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using static GoldBull.TextExtract.Shared.TemplateBuilder;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of the allocation expectations of section 8.1 of the TextExtract specification for template sets: a line that no rule matches allocates nothing, whether
/// its rule has a screen or runs on the backtracking engine, so the memory of a string run does not grow with the number of lines; and
/// a span is copied to a string once for all the templates of the set, not once per template.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
public sealed class SetAllocationTests
{
	private const string NOISE_LINE = "zzzzzzzzzzzzzzz\n";

	private static TemplateSet CreateSet()
	{
		TextExtractTemplate[] templates =
		[
			Compile(OneRule(@"{{ID}}", @"ID `\d+` key")),
			Compile(OneRule(@"{{ID}}\s+{{A}}", @"ID `\d+` key", @"A `\S+`")),
			Compile(OneRule(@"{{ID}}(?=\s)\s+{{B}}", @"ID `\d+` key", @"B `\S+`")),
		];
		TemplateSetResult created = TemplateSet.Create("noise", templates);
		Assert.True(created.Succeeded);
		return created.Set!;
	}

	private static string Noise(int lines)
	{
		return string.Concat(Enumerable.Repeat(NOISE_LINE, lines));
	}

	private static long AllocatedBy(Action action)
	{
		long before = GC.GetAllocatedBytesForCurrentThread();
		action();
		return GC.GetAllocatedBytesForCurrentThread() - before;
	}

	/// <summary>Running a set over a string allocates the same for 200 lines as for 20,000 that no rule matches: nothing is allocated per line (the screens are built on the first run, which the test does first).</summary>
	[Fact]
	public void Extract_StringOfUnmatchedLines_AllocatesNothingPerLine()
	{
		// Arrange
		TemplateSet set = CreateSet();
		string small = Noise(200);
		string large = Noise(20_000);
		_ = set.Extract(small);
		_ = set.Extract(large);

		// Act
		long smallBytes = AllocatedBy(() => set.Extract(small));
		long largeBytes = AllocatedBy(() => set.Extract(large));

		// Assert
		Assert.True(largeBytes - smallBytes < 16 * 1024, "Allocated " + Inv(smallBytes) + " bytes for 200 lines and " + Inv(largeBytes) + " bytes for 20,000.");
	}

	/// <summary>A span is copied to a string once for the whole set: the allocation is that of one copy, not of one copy per template.</summary>
	[Fact]
	public void Extract_Span_IsCopiedOnceForAllTheTemplates()
	{
		// Arrange
		TemplateSet set = CreateSet();
		string text = Noise(20_000);
		long copyBytes = (long)text.Length * sizeof(char);
		_ = set.Extract(text);
		_ = set.Extract(text.AsSpan());

		// Act
		long bytes = AllocatedBy(() => set.Extract(text.AsSpan()));

		// Assert
		Assert.True(bytes < copyBytes * 3 / 2, "Allocated " + Inv(bytes) + " bytes for a span whose copy is " + Inv(copyBytes) + " bytes, with three templates.");
	}
}
