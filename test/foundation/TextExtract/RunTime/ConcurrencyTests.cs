// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

/// <summary>
/// Tests of thread safety (section 8.1 of the TextExtract specification): a compiled template is immutable but for the lazy publication of the screens, each
/// <c>Extract</c> call owns its mutable state, and many parallel calls on one template give the results of sequential calls.
/// Every test uses a freshly read template, so that the screens are cold when the threads race to build them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Usage", "xUnit1051:Calls to methods which accept CancellationToken should use TestContext.Current.CancellationToken", Justification = "The extraction under test is synchronous CPU-bound work that observes its token only every 64 lines; the tests of cancellation pass tokens of their own.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "Test code: xUnit1030 forbids ConfigureAwait(false) in test methods.")]
public sealed class ConcurrencyTests
{
	private const string TEMPLATE = """
		textextract 1

		field HOST   `\S+`  carry
		field IFACE  `\S+`
		field STATE  `up|down`
		field TAGS   `\S+`  collect placeholder "-"
		field TOTAL  `\d+`  backfill

		at-end discard

		state Start
				match `host\s+{{HOST}}`
				match `if\s+{{IFACE}}\s+{{STATE}}(\s+tag\s+{{TAGS}})?` then emit
				match `chk\s+{{TOTAL}}(?=;)`
				match `total\s+{{TOTAL}}`
				match `bad` then abort "bad line"
		""";

	private const int THREADS = 16;

	private const int ROUNDS = 8;

	private static string Text(int variant)
	{
		StringBuilder builder = new();
		builder.Append("host h").Append(Inv(variant)).Append('\n');
		for (int i = 0; i < 20 + variant; i++)
		{
			builder.Append("if Gi0/").Append(Inv(i)).Append(i % 2 == 0 ? " up" : " down");
			if (i % 3 == 0)
			{
				builder.Append(" tag t").Append(Inv(i));
			}

			builder.Append('\n');
			if (i % 7 == 0)
			{
				builder.Append("noise ").Append(Inv(i)).Append('\n');
			}
		}

		builder.Append("chk 5;\n").Append("total ").Append(Inv(variant)).Append('\n');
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

	private static ExtractResult[] Baseline(string[] texts)
	{
		TextExtractTemplate template = Compile(TEMPLATE);
		return [.. texts.Select(text => template.Extract(text))];
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Failures of the worker threads are collected and reported by the calling test.")]
	private static void RunThreads(int count, Action<int> work)
	{
		ConcurrentBag<string> failures = [];
		using Barrier barrier = new(count);
		Thread[] threads = new Thread[count];
		for (int t = 0; t < count; t++)
		{
			int index = t;
			threads[t] = new Thread(() =>
			{
				try
				{
					barrier.SignalAndWait();
					work(index);
				}
				catch (Exception exception)
				{
					failures.Add(exception.ToString());
				}
			})
			{
				IsBackground = true,
			};
			threads[t].Start();
		}

		foreach (Thread thread in threads)
		{
			Assert.True(thread.Join(TimeSpan.FromMinutes(3)), "A thread did not finish.");
		}

		Assert.Empty(failures);
	}

	/// <summary>Many threads that race to use a cold template get exactly the results of sequential calls, successes and the failure alike.</summary>
	[Fact]
	public void Extract_ManyThreadsOnAColdTemplate_AllGetTheSequentialResults()
	{
		// Arrange
		string[] texts = Texts();
		ExtractResult[] expected = Baseline(texts);
		Assert.False(expected[8].Succeeded);
		Assert.True(expected[0].Succeeded);

		// Act & Assert
		for (int round = 0; round < ROUNDS; round++)
		{
			TextExtractTemplate template = Compile(TEMPLATE);
			RunThreads(
				THREADS,
				index =>
				{
					for (int i = 0; i < texts.Length; i++)
					{
						int which = (index + i) % texts.Length;
						AssertSameResult(expected[which], template.Extract(texts[which]));
					}
				});
		}
	}

	/// <summary>The same through every input form at once: strings, spans and readers on the same template.</summary>
	[Fact]
	public void Extract_ManyThreadsWithEveryInputForm_AllGetTheSequentialResults()
	{
		// Arrange
		string[] texts = Texts();
		ExtractResult[] expected = Baseline(texts);
		InputForm[] forms = AllForms();

		// Act & Assert
		for (int round = 0; round < ROUNDS / 2; round++)
		{
			TextExtractTemplate template = Compile(TEMPLATE);
			RunThreads(
				THREADS,
				index =>
				{
					for (int i = 0; i < texts.Length; i++)
					{
						int which = (index + i) % texts.Length;
						InputForm form = forms[(index + i) % forms.Length];
						AssertSameResult(expected[which], RunForm(template, texts[which], form));
					}
				});
		}
	}

	/// <summary>Threads that use different options on one template do not see each other's limits.</summary>
	[Fact]
	public void Extract_ManyThreadsWithDifferentLimits_EachSeesItsOwnLimits()
	{
		// Arrange
		TextExtractTemplate template = Compile(TEMPLATE);
		string text = Text(5);
		ExtractOptions tight = With(ExtractLimits.Default with { MaxRecords = 3 });
		ExtractResult relaxed = Compile(TEMPLATE).Extract(text);
		ExtractResult limited = Compile(TEMPLATE).Extract(text, tight);
		Assert.True(relaxed.Succeeded);
		Assert.False(limited.Succeeded);

		// Act & Assert
		RunThreads(
			THREADS,
			index =>
			{
				for (int i = 0; i < 20; i++)
				{
					bool useTight = (index + i) % 2 == 0;
					ExtractResult result = useTight ? template.Extract(text, tight) : template.Extract(text);
					AssertSameResult(useTight ? limited : relaxed, result);
				}
			});
	}

	/// <summary>Reading the same source on several threads gives templates that behave alike: there is no static mutable state.</summary>
	[Fact]
	public void Parse_ManyThreadsOnTheSameSource_GiveTemplatesThatBehaveAlike()
	{
		// Arrange
		string source = Fence(TEMPLATE);
		string text = Text(4);
		ExtractResult expected = Compile(TEMPLATE).Extract(text);
		ConcurrentBag<TextExtractTemplate> templates = [];

		// Act
		RunThreads(
			THREADS,
			_ =>
			{
				TemplateParseResult parsed = TextExtractTemplate.Parse(source);
				Assert.True(parsed.Succeeded);
				templates.Add(parsed.Template!);
				AssertSameResult(expected, parsed.Template!.Extract(text));
			});

		// Assert
		Assert.Equal(THREADS, templates.Count);
		Assert.All(templates, template => AssertSameResult(expected, template.Extract(text)));
	}

	/// <summary>Asynchronous extractions that overlap on one template give the sequential results.</summary>
	[Fact]
	public async Task ExtractAsync_ManyOverlappingCalls_AllGetTheSequentialResults()
	{
		// Arrange
		string[] texts = Texts();
		ExtractResult[] expected = Baseline(texts);
		TextExtractTemplate template = Compile(TEMPLATE);

		// Act
		Task<ExtractResult>[] tasks = new Task<ExtractResult>[texts.Length * 4];
		for (int i = 0; i < tasks.Length; i++)
		{
			string text = texts[i % texts.Length];
			tasks[i] = Task.Run(
				async () =>
				{
					using StringReader reader = new(text);
					return await template.ExtractAsync(reader).ConfigureAwait(false);
				});
		}

		ExtractResult[] results = await Task.WhenAll(tasks);

		// Assert
		for (int i = 0; i < results.Length; i++)
		{
			AssertSameResult(expected[i % texts.Length], results[i]);
		}
	}

	/// <summary>The results handed out are independent of each other: a result of one call is not changed by another call.</summary>
	[Fact]
	public void Extract_ResultsOfSeparateCalls_AreIndependent()
	{
		// Arrange
		TextExtractTemplate template = Compile(TEMPLATE);
		string text = Text(2);

		// Act
		ExtractResult first = template.Extract(text);
		string[] before = Render(first);
		_ = template.Extract(Text(7));
		_ = template.Extract(Text(3) + "bad\n");

		// Assert
		Assert.Equal(before, Render(first));
		AssertSameResult(first, template.Extract(text));
	}
}
