// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// Tests of the runner of one fixture, with a parser double: what it asks the parser, how it reads the files, and how it judges each outcome
/// (records that equal the expected ones, no record expected, a status that is not the expected one, a file that is missing or malformed).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureRunnerTests
{
	private const string ID = "cisco_ios/show_version/case";
	private const string ONE_RECORD = "parsed_sample:\n  - name: \"a\"\n";

	private static ConformanceFixture Write(TemporaryDirectory directory, byte[]? raw, string? yaml)
	{
		if (raw is not null)
		{
			directory.WriteBytes(ID + ".raw", raw);
		}

		if (yaml is not null)
		{
			directory.WriteText(ID + ".yml", yaml);
		}

		return ConformanceFixture.FromId(directory.FullPath, ID);
	}

	private static StubCliOutputParser Parsing(params IReadOnlyList<ParsedRecord> records) => new(() => new ParseOutcome(ParseStatus.Parsed, records));

	private static StubCliOutputParser Reporting(ParseStatus status, string? error = null) => new(() => new ParseOutcome(status, [], error));

	/// <summary>The runner asks the parser for the platform of the first directory, the command of the second, and the text of the device output.</summary>
	[Fact]
	public void Run_Fixture_AsksTheParserForPlatformCommandAndOutput()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "line one\nline two\n"u8.ToArray(), ONE_RECORD);
		StubCliOutputParser parser = Parsing(ParsedRecords.Scalars(("name", "a")));

		// Act
		string? failure = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.Null(failure);
		(string platform, string command, string rawOutput) = Assert.Single(parser.Calls);
		Assert.Equal("cisco_ios", platform);
		Assert.Equal("show version", command);
		Assert.Equal("line one\nline two\n", rawOutput);
	}

	/// <summary>The device output reaches the parser as it is in the file: carriage returns, non-ASCII characters and a missing final newline are kept.</summary>
	[Fact]
	public void Run_OutputWithCrLfAndNonAsciiAndNoFinalNewline_ReachesTheParserUnchanged()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "café\r\nbar"u8.ToArray(), ONE_RECORD);
		StubCliOutputParser parser = Parsing(ParsedRecords.Scalars(("name", "a")));

		// Act
		_ = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.Equal("café\r\nbar", Assert.Single(parser.Calls).RawOutput);
	}

	/// <summary>A byte-order mark at the start of the output is not dropped.</summary>
	[Fact]
	public void Run_OutputWithAByteOrderMark_KeepsTheMarkAsACharacter()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, [0xEF, 0xBB, 0xBF, (byte)'x'], ONE_RECORD);
		StubCliOutputParser parser = Parsing(ParsedRecords.Scalars(("name", "a")));

		// Act
		_ = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.Equal("﻿x", Assert.Single(parser.Calls).RawOutput);
	}

	/// <summary>Records that differ from the expected ones are reported with the fixture, the record and the key.</summary>
	[Fact]
	public void Run_RecordsThatDiffer_NamesTheFixtureTheRecordAndTheKey()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), ONE_RECORD);
		StubCliOutputParser parser = Parsing(ParsedRecords.Scalars(("name", "b")));

		// Act
		string? failure = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": record 1 of 1, key 'name': expected \"a\" but was \"b\"", failure, StringComparison.Ordinal);
	}

	/// <summary>A fixture that expects records but gets the status <see cref="ParseStatus.TemplateNotFound"/> fails with the status.</summary>
	[Fact]
	public void Run_RecordsExpectedAndTemplateNotFound_FailsNamingTheStatus()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), ONE_RECORD);

		// Act
		string? failure = FixtureRunner.Run(Reporting(ParseStatus.TemplateNotFound, "no entry"), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": expected 1 records but the parser reported TemplateNotFound", failure, StringComparison.Ordinal);
		Assert.Contains("no entry", failure, StringComparison.Ordinal);
	}

	/// <summary>A fixture that expects records but gets a failed parse fails with the status and the error text of the parser.</summary>
	[Fact]
	public void Run_RecordsExpectedAndParserFailed_FailsNamingTheStatusAndTheError()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), ONE_RECORD);

		// Act
		string? failure = FixtureRunner.Run(Reporting(ParseStatus.Failed, "the template failed"), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.Contains("the parser reported Failed with 0 records: the template failed", failure, StringComparison.Ordinal);
	}

	/// <summary>An error text of the parser that is very long is cut in the report.</summary>
	[Fact]
	public void Run_VeryLongErrorText_IsCutInTheReport()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), ONE_RECORD);

		// Act
		string? failure = FixtureRunner.Run(Reporting(ParseStatus.Failed, new string('e', 5000)), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.True(failure.Length < 700, "the report must not quote the whole error text");
		Assert.EndsWith("...", failure, StringComparison.Ordinal);
	}

	/// <summary>A fixture that expects no record and whose output is empty or blank must get the status <see cref="ParseStatus.Failed"/>: it says nothing about the device.</summary>
	/// <param name="output">The device output.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" \r\n\t\r\n")]
	public void Run_NoRecordExpectedForABlankOutputAndParserFailed_ReturnsNull(string output)
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, Encoding.UTF8.GetBytes(output), "parsed_sample: []\n");

		// Act
		string? failure = FixtureRunner.Run(Reporting(ParseStatus.Failed, "no records"), fixture);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>A fixture that expects no record for an output with lines must get the status <see cref="ParseStatus.Empty"/> and nothing else.</summary>
	/// <param name="status">The status the parser reports.</param>
	/// <param name="accepted">Whether the fixture reproduces.</param>
	[Theory]
	[InlineData(ParseStatus.Empty, true)]
	[InlineData(ParseStatus.Failed, false)]
	[InlineData(ParseStatus.Parsed, false)]
	public void Run_NoRecordExpectedForAnOutputWithLines_AcceptsAnEmptyParseOnly(ParseStatus status, bool accepted)
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), "parsed_sample: []\n");

		// Act
		string? failure = FixtureRunner.Run(Reporting(status), fixture);

		// Assert
		Assert.Equal(accepted, failure is null);
		if (!accepted)
		{
			Assert.StartsWith(ID + ": no record is expected, so the parser must report Empty", failure, StringComparison.Ordinal);
		}
	}

	/// <summary>An empty or blank output is not an empty parse: such a fixture fails when the parser reports <see cref="ParseStatus.Empty"/>.</summary>
	/// <param name="output">The device output.</param>
	[Theory]
	[InlineData("")]
	[InlineData(" \r\n\t\r\n")]
	public void Run_NoRecordExpectedForABlankOutputAndParserEmpty_Fails(string output)
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, Encoding.UTF8.GetBytes(output), "parsed_sample: []\n");

		// Act
		string? failure = FixtureRunner.Run(Reporting(ParseStatus.Empty), fixture);

		// Assert
		Assert.StartsWith(ID + ": no record is expected, so the parser must report Failed", failure, StringComparison.Ordinal);
	}

	/// <summary>A fixture that expects no record fails when the parser reports records.</summary>
	[Fact]
	public void Run_NoRecordExpectedAndParserParsedRecords_Fails()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), "parsed_sample: []\n");

		// Act
		string? failure = FixtureRunner.Run(Parsing(ParsedRecords.Scalars(("name", "a"))), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": no record is expected", failure, StringComparison.Ordinal);
		Assert.Contains("Parsed with 1 records", failure, StringComparison.Ordinal);
	}

	/// <summary>A fixture that expects no record fails when the parser reports a parse without records.</summary>
	[Fact]
	public void Run_NoRecordExpectedAndParserParsedNoRecords_Fails()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, [], "parsed_sample: []\n");

		// Act
		string? failure = FixtureRunner.Run(Parsing(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.Contains("Parsed with 0 records", failure, StringComparison.Ordinal);
	}

	/// <summary>A fixture that expects no record fails when no template is found.</summary>
	[Fact]
	public void Run_NoRecordExpectedAndTemplateNotFound_Fails()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, [], "parsed_sample: []\n");

		// Act
		string? failure = FixtureRunner.Run(Reporting(ParseStatus.TemplateNotFound), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.Contains("TemplateNotFound", failure, StringComparison.Ordinal);
	}

	/// <summary>A missing device output is reported with the fixture, and the parser is not asked.</summary>
	[Fact]
	public void Run_MissingRawFile_FailsNamingTheFixtureWithoutAskingTheParser()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, null, ONE_RECORD);
		StubCliOutputParser parser = Parsing();

		// Act
		string? failure = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": the device output cannot be read", failure, StringComparison.Ordinal);
		Assert.Empty(parser.Calls);
	}

	/// <summary>A missing file of expected records is reported with the fixture, and the parser is not asked.</summary>
	[Fact]
	public void Run_MissingExpectedFile_FailsNamingTheFixtureWithoutAskingTheParser()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), null);
		StubCliOutputParser parser = Parsing();

		// Act
		string? failure = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": the expected records cannot be read", failure, StringComparison.Ordinal);
		Assert.Empty(parser.Calls);
	}

	/// <summary>A device output that is not valid UTF-8 is reported and not decoded with replacement characters.</summary>
	[Fact]
	public void Run_OutputThatIsNotUtf8_FailsNamingTheFixture()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, [(byte)'a', 0xC3, 0x28], ONE_RECORD);
		StubCliOutputParser parser = Parsing();

		// Act
		string? failure = FixtureRunner.Run(parser, fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": the device output cannot be read", failure, StringComparison.Ordinal);
		Assert.Empty(parser.Calls);
	}

	/// <summary>An expected-records file that is not YAML, or has another shape, is reported with the fixture.</summary>
	[Theory]
	[InlineData("parsed_sample: [\"unterminated")]
	[InlineData("parsed_sample: \"not a sequence\"\n")]
	public void Run_MalformedExpectedFile_FailsNamingTheFixture(string yaml)
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "x"u8.ToArray(), yaml);

		// Act
		string? failure = FixtureRunner.Run(Parsing(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith(ID + ": the expected records cannot be read", failure, StringComparison.Ordinal);
	}

	/// <summary>Null arguments are refused with the name of the parameter.</summary>
	[Fact]
	public void Run_NullArguments_ThrowWithTheParameterName()
	{
		// Arrange
		ConformanceFixture fixture = new("root", "p", "c", "n");

		// Act
		ArgumentNullException parserNull = Assert.Throws<ArgumentNullException>(() => FixtureRunner.Run(null!, fixture));
		ArgumentNullException fixtureNull = Assert.Throws<ArgumentNullException>(() => FixtureRunner.Run(Parsing(), null!));

		// Assert
		Assert.Equal("parser", parserNull.ParamName);
		Assert.Equal("fixture", fixtureNull.ParamName);
	}
}
