// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Running;
using GoldBull.TextExtract.Shared;
using GoldBull.TextExtract.Support;
using static GoldBull.TextExtract.Shared.FormRuns;
using static GoldBull.TextExtract.Shared.TemplateTexts;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.RunTime;

public sealed partial class BoundedReaderTests
{
	/// <summary>The seeds of the generated texts: the largest length of a text and the largest delivery of a read.</summary>
	public static TheoryData<int, int, int> Generated => new()
	{
		{ 1, 40, 1 },
		{ 2, 40, 2 },
		{ 3, 40, 3 },
		{ 4, 200, 5 },
		{ 5, 200, 64 },
		{ 6, 20_000, 7 },
		{ 7, 20_000, 5000 },
		{ 8, 20_000, 4096 },
	};

	/// <summary>The lines are those of <see cref="TextReader.ReadLine"/>, for generated texts delivered in pieces of any size.</summary>
	/// <param name="seed">The seed of the generator.</param>
	/// <param name="length">The largest length of the text.</param>
	/// <param name="delivery">The largest number of characters one read hands out.</param>
	[Theory]
	[MemberData(nameof(Generated))]
	public async Task Read_GeneratedTexts_GivesTheLinesOfReadLine(int seed, int length, int delivery)
	{
		// Arrange
		Random random = new(seed * 31);
		for (int round = 0; round < 25; round++)
		{
			string text = RandomText(random, length);
			List<string> expected = LinesOfAStringReader(text);
			using CountingReader synchronous = new(text, delivery);
			using CountingReader asynchronous = new(text, delivery);

			// Act
			List<string> actual = SplitBySynchronousReads(synchronous);
			List<string> actualAsync = await SplitByReadsOfTasksAsync(asynchronous);

			// Assert
			Assert.Equal(expected, actual);
			Assert.Equal(expected, actualAsync);
		}
	}

	private static List<string> LinesOfAStringReader(string text)
	{
		List<string> lines = [];
		using StringReader reader = new(text);
		for (string? line = reader.ReadLine(); line is not null; line = reader.ReadLine())
		{
			lines.Add(line);
		}

		return lines;
	}

	private static List<string> SplitBySynchronousReads(TextReader reader)
	{
		using BoundedLineSource source = new(reader, ExtractLimits.Default);
		List<string> lines = [];
		BoundedLineSource.Outcome outcome = source.Read();
		while (outcome == BoundedLineSource.Outcome.Line)
		{
			lines.Add(source.Line);
			outcome = source.Read();
		}

		Assert.Equal(BoundedLineSource.Outcome.End, outcome);
		return lines;
	}

	private static async Task<List<string>> SplitByReadsOfTasksAsync(TextReader reader)
	{
		using BoundedLineSource source = new(reader, ExtractLimits.Default);
		List<string> lines = [];
		BoundedLineSource.Outcome outcome = await source.ReadAsync(TestContext.Current.CancellationToken);
		while (outcome == BoundedLineSource.Outcome.Line)
		{
			lines.Add(source.Line);
			outcome = await source.ReadAsync(TestContext.Current.CancellationToken);
		}

		Assert.Equal(BoundedLineSource.Outcome.End, outcome);
		return lines;
	}

	/// <summary>A text of letters and terminators, with long runs of letters now and then when the text may be long.</summary>
	private static string RandomText(Random random, int length)
	{
		int target = random.Next(length + 1);
		StringBuilder builder = new(target);
		while (builder.Length < target)
		{
			switch (random.Next(8))
			{
				case 0:
					builder.Append('\r');
					break;
				case 1:
					builder.Append('\n');
					break;
				case 2:
					builder.Append("\r\n");
					break;
				case 3 when length > CHUNK:
					builder.Append('b', random.Next(CHUNK * 2));
					break;
				default:
					builder.Append('a');
					break;
			}
		}

		return builder.ToString();
	}
}
