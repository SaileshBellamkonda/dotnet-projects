// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Templates.TextExtract.Providers;

namespace GoldBull.NetTiller.Templates.TextExtract.Parsing;

/// <summary>
/// Tests of the thread safety of <see cref="TextExtractCliOutputParser"/>: many parallel parses through one parser, from a cold start so that the lazy
/// build of the library races, give the same outcomes as the same parses done one after the other.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ParserConcurrencyTests
{
	private const int ITERATIONS = 160;
	private const int PARALLELISM = 8;

	private static ParallelOptions Options() => new() { MaxDegreeOfParallelism = PARALLELISM, CancellationToken = TestContext.Current.CancellationToken };

	private static string ParseByName(TextExtractCliOutputParser parser) =>
		OutcomeSnapshot.Of(parser.TryParse("ignored", "ignored", ParsingTemplates.INTERFACES_OUTPUT, templateName: ParsingTemplates.INTERFACES));

	private static string[] ParseAll(TextExtractCliOutputParser parser, (string Platform, string Command, string Output)[] workloads, bool parallel)
	{
		string[] snapshots = new string[ITERATIONS];
		void Run(int index)
		{
			(string platform, string command, string output) = workloads[index % workloads.Length];
			snapshots[index] = OutcomeSnapshot.Of(parser.TryParse(platform, command, output));
		}

		if (parallel)
		{
			_ = Parallel.For(0, ITERATIONS, Options(), Run);
		}
		else
		{
			for (int i = 0; i < ITERATIONS; i++)
			{
				Run(i);
			}
		}

		return snapshots;
	}

	/// <summary>Parallel parses over in-memory templates, whose outcomes differ (records, a set, a failure, no template), give the outcomes of the sequential parses.</summary>
	[Fact]
	public void TryParse_ManyParallelParsesOverInMemoryTemplates_GiveTheOutcomesOfTheSequentialParses()
	{
		// Arrange
		(string Platform, string Command, string Output)[] workloads =
		[
			(ParsingTemplates.PLATFORM, "show interfaces", ParsingTemplates.INTERFACES_OUTPUT),
			(ParsingTemplates.PLATFORM, "show joined", ParsingTemplates.JOINED_OUTPUT),
			(ParsingTemplates.PLATFORM, "show abort", "a ok\nnot ok at all\n"),
			(ParsingTemplates.PLATFORM, "show nothing-like-it", "x\n"),
		];
		string[] expected = ParseAll(InMemoryTemplates.Parser(), workloads, parallel: false);

		// Act
		string[] actual = ParseAll(InMemoryTemplates.Parser(), workloads, parallel: true);

		// Assert
		Assert.Equal(expected, actual);
		Assert.Contains(actual, static snapshot => snapshot.StartsWith("Parsed|", StringComparison.Ordinal));
		Assert.Contains(actual, static snapshot => snapshot.StartsWith("Failed|", StringComparison.Ordinal));
		Assert.Contains(actual, static snapshot => snapshot.StartsWith("TemplateNotFound|", StringComparison.Ordinal));
	}

	/// <summary>Parallel parses over the pack of a vendor that has not been used yet, which reads its catalog and builds its library while they run, give the outcomes of the sequential parses.</summary>
	[Fact]
	public void TryParse_ManyParallelParsesOverAColdPack_GiveTheOutcomesOfTheSequentialParses()
	{
		// Arrange
		(string Platform, string Command, string Output)[] workloads =
		[
			(SampleTemplates.ARISTA_PLATFORM, SampleTemplates.ARISTA_HOSTNAME_COMMAND, SampleTemplates.ARISTA_HOSTNAME_OUTPUT),
			(SampleTemplates.ARISTA_PLATFORM, SampleTemplates.ARISTA_ROUTE_COMMAND, SampleTemplates.RouteOutput()),
			("cisco_xe", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION),
			("no_such_platform", BundleSamples.VERSION_COMMAND, BundleSamples.SHOW_VERSION),
		];
		using ServiceProvider sequentialHost = SampleTemplates.AristaPackHost();
		using ServiceProvider parallelHost = SampleTemplates.AristaPackHost();
		string[] expected = ParseAll(new TextExtractCliOutputParser(sequentialHost.GetRequiredService<ITextExtractTemplateProvider>()), workloads, parallel: false);

		// Act
		string[] actual = ParseAll(new TextExtractCliOutputParser(parallelHost.GetRequiredService<ITextExtractTemplateProvider>()), workloads, parallel: true);

		// Assert
		Assert.Equal(expected, actual);
		Assert.Contains(actual, static snapshot => snapshot.StartsWith("Parsed|", StringComparison.Ordinal));
		Assert.Contains(actual, static snapshot => snapshot.StartsWith("TemplateNotFound|", StringComparison.Ordinal));
	}

	/// <summary>Parallel parses by name, which read the same template at once, give the outcomes of the sequential parses.</summary>
	[Fact]
	public void TryParse_ManyParallelParsesByName_GiveTheOutcomesOfTheSequentialParses()
	{
		// Arrange
		string[] expected = new string[ITERATIONS];
		string[] actual = new string[ITERATIONS];
		TextExtractCliOutputParser sequential = InMemoryTemplates.Parser();
		TextExtractCliOutputParser shared = InMemoryTemplates.Parser();

		// Act
		for (int i = 0; i < ITERATIONS; i++)
		{
			expected[i] = ParseByName(sequential);
		}

		_ = Parallel.For(0, ITERATIONS, Options(), index => actual[index] = ParseByName(shared));

		// Assert
		Assert.Equal(expected, actual);
		Assert.StartsWith("Parsed|", actual[0], StringComparison.Ordinal);
	}
}
