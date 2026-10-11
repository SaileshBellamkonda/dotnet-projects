// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.DiagnosticFormat;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Shared.ThreadRunner;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Sets;

/// <summary>
/// Tests of the thread safety of template sets (section 8.1 of the TextExtract specification): a set and its templates are immutable but for the lazy publication of
/// screens, each extraction owns its state, and many threads that run one set get the results of sequential runs. Every test builds
/// its templates afresh so that the screens are cold when the threads race to build them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class SetConcurrencyTests
{
	private const int THREADS = 16;

	private const string LOOKAHEAD_ADDRESSES = """
		textextract 1

		field ID  `\d+`  key
		field IP  `\S+`  collect

		state Start
				match `ip\s+{{ID}}\s+{{IP}}(?=\s*$)` then emit
				match `bad` then abort "bad line"
		""";

	private static TemplateSet CreateColdSet()
	{
		TemplateSetResult created = TemplateSet.Create("hosts", [Compile(HOSTS), Compile(LOOKAHEAD_ADDRESSES)], ["hosts", "addresses"]);
		Assert.True(created.Succeeded, Describe(created.Diagnostics));
		return created.Set!;
	}

	private static string Text(int variant)
	{
		StringBuilder builder = new();
		for (int i = 0; i < 10 + variant; i++)
		{
			builder.Append("host ").Append(Inv(i)).Append(" h").Append(Inv(i)).Append('\n');
			if (i % 3 != 0)
			{
				builder.Append("ip ").Append(Inv(i)).Append(" 10.0.").Append(Inv(variant)).Append('.').Append(Inv(i)).Append('\n');
			}
		}

		return builder.ToString();
	}

	private static string[] Texts()
	{
		string[] texts = new string[9];
		for (int i = 0; i < 8; i++)
		{
			texts[i] = Text(i + 1);
		}

		texts[8] = Text(3) + "bad\n";
		return texts;
	}

	/// <summary>Many threads that race to use a cold set, with every input form, get the results of sequential runs, the failure included.</summary>
	[Fact]
	public void Extract_ManyThreadsOnAColdSet_AllGetTheSequentialResults()
	{
		// Arrange
		string[] texts = Texts();
		TemplateSet reference = CreateColdSet();
		ExtractResult[] expected = [.. texts.Select(text => reference.Extract(text))];
		TemplateSet shared = CreateColdSet();
		InputForm[] forms = AllForms();

		// Act & Assert
		Run(
			THREADS,
			thread =>
			{
				for (int round = 0; round < 4; round++)
				{
					for (int i = 0; i < texts.Length; i++)
					{
						int index = (i + thread) % texts.Length;
						InputForm form = forms[(thread + round + i) % forms.Length];
						AssertSameResult(expected[index], RunForm(shared, texts[index], form));
					}
				}
			});
		Assert.True(expected[0].Succeeded);
		Assert.False(expected[8].Succeeded);
	}

	/// <summary>The results of separate runs are independent objects: one thread's result does not change when another thread runs.</summary>
	[Fact]
	public void Extract_ResultsOfSeparateRuns_AreIndependent()
	{
		// Arrange
		TemplateSet set = CreateColdSet();
		string text = Text(2);
		ExtractResult first = set.Extract(text);
		string[] before = Render(first);

		// Act
		Run(THREADS, _ => set.Extract(text));

		// Assert
		Assert.Equal(before, Render(first));
		Assert.NotSame(first.Records, set.Extract(text).Records);
	}

	/// <summary>Many overlapping <c>ExtractAsync</c> calls on one set all give the sequential result.</summary>
	[Fact]
	public async Task ExtractAsync_ManyOverlappingCalls_AllGetTheSequentialResult()
	{
		// Arrange
		TemplateSet set = CreateColdSet();
		string text = Text(5);
		ExtractResult expected = CreateColdSet().Extract(text);

		// Act
		Task<ExtractResult>[] tasks = [.. Enumerable.Range(0, THREADS).Select(_ => Task.Run(async () =>
		{
			using StringReader reader = new(text);
			return await set.ExtractAsync(reader);
		}))];
		ExtractResult[] results = await Task.WhenAll(tasks);

		// Assert
		foreach (ExtractResult result in results)
		{
			AssertSameResult(expected, result);
		}
	}

	/// <summary>Sets created at the same moment from the same template objects are equivalent: templates are safe to share between sets.</summary>
	[Fact]
	public void Create_ManyThreadsFromTheSameTemplates_GiveEquivalentSets()
	{
		// Arrange
		TextExtractTemplate first = Compile(HOSTS);
		TextExtractTemplate second = Compile(LOOKAHEAD_ADDRESSES);
		string text = Text(4);
		ExtractResult expected = CreateColdSet().Extract(text);
		TemplateSet?[] sets = new TemplateSet?[THREADS];

		// Act
		Run(
			THREADS,
			thread =>
			{
				TemplateSetResult created = TemplateSet.Create("hosts", [first, second], ["hosts", "addresses"]);
				Assert.True(created.Succeeded, Describe(created.Diagnostics));
				sets[thread] = created.Set;
			});

		// Assert
		foreach (TemplateSet? set in sets)
		{
			Assert.NotNull(set);
			Assert.Equal(["ID", "NAME", "IP"], set.FieldNames.ToArray());
			AssertSameResult(expected, set.Extract(text));
		}
	}

	/// <summary>Different options on different threads do not leak into each other: each thread sees its own limit.</summary>
	[Fact]
	public void Extract_ManyThreadsWithDifferentLimits_EachSeesItsOwnLimit()
	{
		// Arrange
		TemplateSet set = CreateColdSet();
		string text = Text(6);
		int hostCount = 16;

		// Act & Assert
		Run(
			THREADS,
			thread =>
			{
				int limit = thread % 2 == 0 ? 1 : 100;
				ExtractResult result = set.Extract(text, With(ExtractLimits.Default with { MaxRecords = limit }));
				if (limit == 1)
				{
					Assert.False(result.Succeeded);
					Assert.Equal("TX1004", result.Diagnostics[^1].Code);
				}
				else
				{
					Assert.True(result.Succeeded, Describe(result.Diagnostics));
					Assert.Equal(hostCount, result.Records.Count);
				}
			});
	}
}
