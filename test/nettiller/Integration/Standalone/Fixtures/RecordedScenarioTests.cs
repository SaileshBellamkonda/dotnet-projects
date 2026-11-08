// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The results of a scenario against fixed literals: the line that a result is written as (every field), the way it is read back from a file with either line end, the scrub of every field, and the texts that the scan looks at.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RecordedScenarioTests
{
	// One result with every field set, written the way the results files hold it: the keys of a record in ordinal order, ASCII only (the escapes are the ones of System.Text.Json).
	private const string ALL_FIELDS_LINE = """{"command":"show x","output":"line 1\nline 2 caf\u00E9","prompt":"r1# ","failed":true,"failureMatch":"% Invalid input","parsed":[{"values":{"a":"1","b":"2"},"lists":{"c":[],"d":["x","y"]}}],"parseError":"no template"}""";

	// One result with every optional field empty.
	private const string NO_OPTIONAL_FIELDS_LINE = """{"command":"c","output":"o","prompt":null,"failed":false,"failureMatch":null,"parsed":null,"parseError":null}""";

	private static RecordedResult AllFields() => new(
		"show x",
		"line 1\nline 2 café",
		"r1# ",
		Failed: true,
		FailureMatch: "% Invalid input",
		Parsed:
		[
			new RecordedRecord(
				new Dictionary<string, string> { ["b"] = "2", ["a"] = "1" },
				new Dictionary<string, IReadOnlyList<string>> { ["d"] = ["x", "y"], ["c"] = [] }),
		],
		ParseError: "no template");

	/// <summary>Verifies that a result with every field is written as the fixed line, with the keys of the record sorted, and that a result with no optional field is written with nulls.</summary>
	[Fact]
	public void ToLines_Results_AreTheFixedLines()
	{
		// Act
		string[] lines = RecordedScenario.ToLines([AllFields(), new RecordedResult("c", "o", Prompt: null, Failed: false, FailureMatch: null, Parsed: null, ParseError: null)]);

		// Assert
		Assert.Equal([ALL_FIELDS_LINE, NO_OPTIONAL_FIELDS_LINE], lines);
	}

	/// <summary>Verifies that the fixed lines are read back into every field, and that writing what was read gives the fixed lines again.</summary>
	[Fact]
	public void FromLines_TheFixedLines_ReadEveryFieldAndWriteBackTheSameLines()
	{
		// Act
		IReadOnlyList<RecordedResult> read = RecordedScenario.FromLines([ALL_FIELDS_LINE, NO_OPTIONAL_FIELDS_LINE]);

		// Assert
		RecordedResult all = read[0];
		Assert.Equal("show x", all.Command);
		Assert.Equal("line 1\nline 2 café", all.Output);
		Assert.Equal("r1# ", all.Prompt);
		Assert.True(all.Failed);
		Assert.Equal("% Invalid input", all.FailureMatch);
		Assert.Equal("no template", all.ParseError);
		RecordedRecord record = Assert.Single(all.Parsed!);
		Assert.Equal([("a", "1"), ("b", "2")], record.Values.OrderBy(static pair => pair.Key, StringComparer.Ordinal).Select(static pair => (pair.Key, pair.Value)));
		Assert.Equal(["x", "y"], record.Lists["d"]);
		Assert.Empty(record.Lists["c"]);
		RecordedResult none = read[1];
		Assert.Equal(("c", "o", false), (none.Command, none.Output, none.Failed));
		Assert.Null(none.Prompt);
		Assert.Null(none.FailureMatch);
		Assert.Null(none.Parsed);
		Assert.Null(none.ParseError);
		Assert.Equal([ALL_FIELDS_LINE, NO_OPTIONAL_FIELDS_LINE], RecordedScenario.ToLines(read));
	}

	/// <summary>Verifies that a results file is read from disk with either line end and no line end at the end, and gives the fixed lines.</summary>
	/// <param name="lineEnd">The line end of the file.</param>
	/// <param name="atTheEnd">The text after the last line.</param>
	[Theory]
	[InlineData("\n", "\n")]
	[InlineData("\r\n", "\r\n")]
	[InlineData("\r\n", "")]
	public void ReadResults_AFileWithEitherLineEnd_GivesTheFixedLines(string lineEnd, string atTheEnd)
	{
		// Arrange
		RecordedPlatform platform = new("scratch", "linux", [new("show x"), new("c")]);
		string folder = Directory.CreateTempSubdirectory("nettiller-results-test-").FullName;
		try
		{
			File.WriteAllText(RecordedFixtures.ResultsPath(platform, folder), ALL_FIELDS_LINE + lineEnd + NO_OPTIONAL_FIELDS_LINE + atTheEnd, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

			// Act
			IReadOnlyList<RecordedResult> results = RecordedFixtures.ReadResults(platform, folder);

			// Assert
			Assert.Equal([ALL_FIELDS_LINE, NO_OPTIONAL_FIELDS_LINE], RecordedScenario.ToLines(results));
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	/// <summary>
	/// Verifies that the scrub reaches every text of a result: the secret of the login is masked and the host name is replaced in the command, the output, the prompt, the failure text, the parse error, the parsed values and the items of the list values, while the keys, the flag and
	/// the order are left as they were.
	/// </summary>
	[Fact]
	public void Scrub_EveryTextOfAResult_IsMaskedAndScrubbed()
	{
		// Arrange
		SecretMasker masker = new(["hunter2xyz"]);
		FixtureScrubber scrubber = new(["linux01"]);
		RecordedResult result = new(
			"cmd hunter2xyz",
			"out hunter2xyz linux01",
			"admin@linux01:~$ ",
			Failed: true,
			FailureMatch: "bad hunter2xyz",
			Parsed:
			[
				new RecordedRecord(
					new Dictionary<string, string> { ["k"] = "v hunter2xyz" },
					new Dictionary<string, IReadOnlyList<string>> { ["l"] = ["a linux01", "b hunter2xyz"] }),
			],
			ParseError: "err linux01");

		// Act
		RecordedResult scrubbed = Assert.Single(RecordedScenario.Scrub([result], masker, scrubber));

		// Assert
		Assert.Equal("cmd ********", scrubbed.Command);
		Assert.Equal("out ******** lab-host", scrubbed.Output);
		Assert.Equal("admin@lab-host:~$ ", scrubbed.Prompt);
		Assert.True(scrubbed.Failed);
		Assert.Equal("bad ********", scrubbed.FailureMatch);
		Assert.Equal("err lab-host", scrubbed.ParseError);
		RecordedRecord record = Assert.Single(scrubbed.Parsed!);
		Assert.Equal([("k", "v ********")], record.Values.Select(static pair => (pair.Key, pair.Value)));
		Assert.Equal("l", Assert.Single(record.Lists).Key);
		Assert.Equal(["a lab-host", "b ********"], record.Lists["l"]);
	}

	/// <summary>Verifies that a result with no optional text stays without it after the scrub.</summary>
	[Fact]
	public void Scrub_AResultWithNoOptionalFields_KeepsThemNull()
	{
		// Act
		RecordedResult scrubbed = Assert.Single(RecordedScenario.Scrub([new RecordedResult("c", "o", Prompt: null, Failed: false, FailureMatch: null, Parsed: null, ParseError: null)], SecretMasker.Empty, new FixtureScrubber()));

		// Assert
		Assert.Equal(NO_OPTIONAL_FIELDS_LINE, Assert.Single(RecordedScenario.ToLines([scrubbed])));
	}

	/// <summary>Verifies the texts that the scan looks at, in order: the command, the output, the prompt, the failure text and the parse error, then for each record the keys and the values and the keys and the items of the lists; an optional text that is not there is left out.</summary>
	[Fact]
	public void Texts_OfAResult_AreEveryTextInOrder()
	{
		// Arrange
		RecordedResult result = new(
			"show x",
			"o",
			"p",
			Failed: false,
			FailureMatch: "f",
			Parsed: [new RecordedRecord(new Dictionary<string, string> { ["k1"] = "v1" }, new Dictionary<string, IReadOnlyList<string>> { ["k2"] = ["i1", "i2"] })],
			ParseError: "e");
		RecordedResult bare = new("c", "o", Prompt: null, Failed: false, FailureMatch: null, Parsed: null, ParseError: null);

		// Act
		IEnumerable<string> texts = RecordedScenario.Texts([result, bare]);

		// Assert
		Assert.Equal(["show x", "o", "p", "f", "e", "k1", "v1", "k2", "i1", "i2", "c", "o"], texts);
	}
}
