// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.TextExtract.Shared;
using static GoldBull.TextExtract.Support.ExtractionSupport;

namespace GoldBull.TextExtract.Conformance;

/// <summary>
/// Tests of the run of one fixture (section 11.2 of the TextExtract internals specification, <see cref="FixtureRunner"/>) over small libraries and fixture trees: a fixture that
/// reproduces, and every way it can fail, with the message that names the fixture and, for a difference, the first differing record
/// and key.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FixtureRunnerTests
{
	private const string PLATFORM = "plat";
	private const string COMMAND_DIRECTORY = "show_thing";

	private const string CATALOG = "catalog 1\nentry `plat` `show thing` uses thing";

	private const string THING =
		"textextract 1\r\n" +
		"\r\n" +
		"field NAME `\\S+`\r\n" +
		"field TAG  `\\S+` collect\r\n" +
		"\r\n" +
		"at-end discard\r\n" +
		"\r\n" +
		"state Start\r\n" +
		"  match `tag\\s+{{TAG}}`\r\n" +
		"  match `name\\s+{{NAME}}` then emit";

	private const string ABORTING =
		"textextract 1\r\n" +
		"\r\n" +
		"field NAME `\\S+`\r\n" +
		"\r\n" +
		"state Start\r\n" +
		"  match `boom` then abort \"bad input\"\r\n" +
		"  match `{{NAME}}` then emit";

	private const string NAMES =
		"textextract 1\r\n" +
		"\r\n" +
		"field ID   `\\d+` key\r\n" +
		"field NAME `\\S+`\r\n" +
		"\r\n" +
		"at-end discard\r\n" +
		"\r\n" +
		"state Start\r\n" +
		"  match `name\\s+{{ID}}\\s+{{NAME}}` then emit";

	private const string ADDRESSES =
		"textextract 1\r\n" +
		"\r\n" +
		"field ID `\\d+` key\r\n" +
		"field IP `\\S+`\r\n" +
		"\r\n" +
		"at-end discard\r\n" +
		"\r\n" +
		"state Start\r\n" +
		"  match `ip\\s+{{ID}}\\s+{{IP}}` then emit";

	private static TemplateLibrary ThingLibrary()
	{
		return new RecordingSource().Add("thing", THING).CreateLibrary(CATALOG);
	}

	private static ConformanceFixture Write(TemporaryDirectory directory, byte[] raw, string yaml, string commandDirectory = COMMAND_DIRECTORY)
	{
		ConformanceFixture fixture = new(directory.FullPath, PLATFORM, commandDirectory, "case1");
		directory.WriteBytes(PLATFORM + "/" + commandDirectory + "/case1.raw", raw);
		directory.WriteText(PLATFORM + "/" + commandDirectory + "/case1.yml", Lf(yaml));
		return fixture;
	}

	private static ConformanceFixture Write(TemporaryDirectory directory, string raw, string yaml, string commandDirectory = COMMAND_DIRECTORY)
	{
		return Write(directory, new UTF8Encoding(false).GetBytes(raw), yaml, commandDirectory);
	}

	private static string? Run(TemplateLibrary library, ConformanceFixture fixture)
	{
		return FixtureRunner.Run(library, fixture, TestContext.Current.CancellationToken);
	}

	/// <summary>A fixture whose records the engine reproduces, a list field included, passes.</summary>
	[Fact]
	public void Run_FixtureThatReproduces_ReturnsNull()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(
			directory,
			"tag a\ntag b\nname x\nname y\n",
			"parsed_sample:\r\n" +
			"  - name: \"x\"\r\n" +
			"    tag:\r\n" +
			"      - \"a\"\r\n" +
			"      - \"b\"\r\n" +
			"  - name: \"y\"\r\n" +
			"    tag: []");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>A device output that is empty (zero bytes) and an expected sequence that is empty agree.</summary>
	[Fact]
	public void Run_EmptyInputAndNoRecords_ReturnsNull()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, [], "parsed_sample: []\n");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>An input with CR LF line ends and no final newline reaches the engine as it is.</summary>
	[Fact]
	public void Run_CrLfInputWithoutFinalNewline_ReturnsNull()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(
			directory,
			"tag a\r\nname x",
			"parsed_sample:\r\n" +
			"  - name: \"x\"\r\n" +
			"    tag:\r\n" +
			"      - \"a\"");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>An input with non-ASCII characters is decoded as UTF-8.</summary>
	[Fact]
	public void Run_NonAsciiInput_IsDecodedAsUtf8()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(
			directory,
			"name café\n",
			"parsed_sample:\r\n" +
			"  - name: \"café\"\r\n" +
			"    tag: []");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>A set of several templates is built through the library and joined on the key: the records carry the union of the fields, and a row without a partner has empty texts.</summary>
	[Fact]
	public void Run_EntryWithTwoTemplates_ComparesTheJoinedRecords()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		TemplateLibrary library = new RecordingSource()
			.Add("names", NAMES)
			.Add("addresses", ADDRESSES)
			.CreateLibrary("catalog 1\nentry `plat` `show thing` uses names, addresses");
		ConformanceFixture fixture = Write(
			directory,
			"name 1 r1\nname 2 r2\nip 1 10.0.0.1\n",
			"parsed_sample:\r\n" +
			"  - id: \"1\"\r\n" +
			"    name: \"r1\"\r\n" +
			"    ip: \"10.0.0.1\"\r\n" +
			"  - id: \"2\"\r\n" +
			"    name: \"r2\"\r\n" +
			"    ip: \"\"");

		// Act
		string? failure = Run(library, fixture);

		// Assert
		Assert.Null(failure);
	}

	/// <summary>A value that differs is reported with the fixture, the record and the key; the text starts with the identifier of the fixture.</summary>
	[Fact]
	public void Run_RecordThatDiffers_NamesTheFixtureTheRecordAndTheKey()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(
			directory,
			"name x\nname y\n",
			"parsed_sample:\r\n" +
			"  - name: \"x\"\r\n" +
			"    tag: []\r\n" +
			"  - name: \"z\"\r\n" +
			"    tag: []");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.Equal("plat/show_thing/case1: record 2 of 2, key 'name': expected \"z\" but was \"y\" (first difference at character 0)", failure);
	}

	/// <summary>A record that the engine did not produce is reported by the counts.</summary>
	[Fact]
	public void Run_MissingRecord_ReportsTheCounts()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(
			directory,
			"name x\n",
			"parsed_sample:\r\n" +
			"  - name: \"x\"\r\n" +
			"    tag: []\r\n" +
			"  - name: \"y\"\r\n" +
			"    tag: []");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith("plat/show_thing/case1: expected 2 records but got 1; the first missing record is record 2 ", failure, StringComparison.Ordinal);
	}

	/// <summary>A command with no entry in the catalog fails the fixture, naming the platform and the command that were looked up.</summary>
	[Fact]
	public void Run_CommandWithoutCatalogEntry_ReportsTheLookup()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "name x\n", "parsed_sample: []\n", "show_other");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.Equal("plat/show_other/case1: no catalog entry matches platform 'plat' and command 'show other'", failure);
	}

	/// <summary>An entry whose template does not exist fails the fixture with the error of the lookup.</summary>
	[Fact]
	public void Run_EntryNamingAMissingTemplate_ReportsTheLookupError()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		TemplateLibrary library = new RecordingSource().CreateLibrary(CATALOG);
		ConformanceFixture fixture = Write(directory, "name x\n", "parsed_sample: []\n");

		// Act
		string? failure = Run(library, fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith("plat/show_thing/case1: the template set of the entry at line 2 could not be built: ", failure, StringComparison.Ordinal);
		Assert.Contains("TX2014", failure, StringComparison.Ordinal);
	}

	/// <summary>An extraction that fails (here by the <c>abort</c> action) fails the fixture with the first error.</summary>
	[Fact]
	public void Run_ExtractionThatFails_ReportsTheFirstError()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		TemplateLibrary library = new RecordingSource().Add("thing", ABORTING).CreateLibrary(CATALOG);
		ConformanceFixture fixture = Write(directory, "a\nboom\n", "parsed_sample: []\n");

		// Act
		string? failure = Run(library, fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith("plat/show_thing/case1: the extraction failed: ", failure, StringComparison.Ordinal);
		Assert.Contains("TX1001", failure, StringComparison.Ordinal);
		Assert.Contains("bad input", failure, StringComparison.Ordinal);
	}

	/// <summary>A device output that is not valid UTF-8 fails the fixture; it is not repaired.</summary>
	[Fact]
	public void Run_InputThatIsNotUtf8_ReportsIt()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, [(byte)'n', 0xFF, 0xFE, (byte)'\n'], "parsed_sample: []\n");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith("plat/show_thing/case1: the device output is not valid UTF-8", failure, StringComparison.Ordinal);
	}

	/// <summary>An expected file that is not YAML fails the fixture.</summary>
	[Fact]
	public void Run_ExpectedFileThatIsNotYaml_ReportsIt()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "name x\n", "parsed_sample: [\n");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith("plat/show_thing/case1: the expected records cannot be read: ", failure, StringComparison.Ordinal);
	}

	/// <summary>An expected file of another shape (a plain text where a double-quoted one belongs) fails the fixture.</summary>
	[Fact]
	public void Run_ExpectedFileOfAnotherShape_ReportsIt()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		ConformanceFixture fixture = Write(directory, "name x\n", "parsed_sample:\n  - name: x\n");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.StartsWith("plat/show_thing/case1: the expected records cannot be read: Record 1, key 'name': a value is not a double-quoted text.", failure, StringComparison.Ordinal);
	}

	/// <summary>A difference deep inside a very long value is reported as a short line, never as the whole file.</summary>
	[Fact]
	public void Run_VeryLongValueThatDiffers_ReportsAShortLine()
	{
		// Arrange
		using TemporaryDirectory directory = new();
		string value = new('v', 60_000);
		ConformanceFixture fixture = Write(
			directory,
			"name " + value + "\n",
			"parsed_sample:\n  - name: \"" + value + "w\"\n    tag: []\n");

		// Act
		string? failure = Run(ThingLibrary(), fixture);

		// Assert
		Assert.NotNull(failure);
		Assert.True(failure.Length < 400, "The message is " + Inv(failure.Length) + " characters long.");
		Assert.Contains("record 1 of 1, key 'name'", failure, StringComparison.Ordinal);
		Assert.DoesNotContain("\n", failure, StringComparison.Ordinal);
	}

	/// <summary>The arguments are checked for null.</summary>
	[Fact]
	public void Run_NullArguments_Throw()
	{
		// Arrange
		TemplateLibrary library = ThingLibrary();
		ConformanceFixture fixture = new("root", PLATFORM, COMMAND_DIRECTORY, "case1");

		// Act & Assert
		Assert.Throws<ArgumentNullException>(() => FixtureRunner.Run(null!, fixture, TestContext.Current.CancellationToken));
		Assert.Throws<ArgumentNullException>(() => FixtureRunner.Run(library, null!, TestContext.Current.CancellationToken));
	}
}
