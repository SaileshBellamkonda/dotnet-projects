// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Xml.Linq;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>
/// Tests of <c>Transform/Format</c>. CSV rows end with CRLF (RFC 4180 section 2) and text that starts as a spreadsheet formula gets an apostrophe
/// (OWASP CSV injection). XML is the reverse of the parse mapping. The output limit is checked before a file appears.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransformFormatTests
{
	[Fact]
	public async Task Format_CsvFromObjects_WritesAHeaderOfAllMembers()
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Csv, """[{"a":"x,y","b":1},{"b":null,"c":true}]""").ConfigureAwait(true);

		Assert.Equal("a,b,c\r\n\"x,y\",1,\r\n,,true\r\n", result.Text);
		Assert.Null(result.LocalPath);
		Assert.Equal(Encoding.UTF8.GetByteCount(result.Text!), result.ByteCount);
	}

	[Theory]
	[InlineData("""[{"a":1,"b":2}]""", "1;2\r\n")]
	[InlineData("[[1,2],[3]]", "1;2\r\n3\r\n")]
	public async Task Format_CsvWithoutAHeader_WritesValuesOnly(string json, string expected)
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Csv, json, new CsvOptionsV1(";", HasHeader: false)).ConfigureAwait(true);

		Assert.Equal(expected, result.Text);
	}

	// A number is not text that someone typed, so a negative one stays a number.
	[Fact]
	public async Task Format_CsvFormulaText_IsEscapedButNumbersAreNot()
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Csv, """[["=1+1","+1","-1","@a",-5]]""", new CsvOptionsV1(HasHeader: false)).ConfigureAwait(true);

		Assert.Equal("'=1+1,'+1,'-1,'@a,-5\r\n", result.Text);
	}

	[Fact]
	public async Task Format_CsvHeaderNames_AreEscapedToo()
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Csv, """[{"=cmd":"v"}]""").ConfigureAwait(true);

		Assert.Equal("'=cmd\r\nv\r\n", result.Text);
	}

	[Fact]
	public async Task Format_CsvWithEscapingOff_KeepsTheText()
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Csv, """[["=1"]]""", new CsvOptionsV1(HasHeader: false, EscapeFormulas: false)).ConfigureAwait(true);

		Assert.Equal("=1\r\n", result.Text);
	}

	[Theory]
	[InlineData("""{"a":1}""")]
	[InlineData("[1,2]")]
	[InlineData("""[{"a":1},[2]]""")]
	[InlineData("""[{"a":{"b":1}}]""")]
	public async Task Format_CsvFromAValueThatIsNotATable_Fails(string json)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.FormatAsync(TransformFormat.Csv, json)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Format_Json_WritesTheValue(bool indented)
	{
		using TransformStepsHost host = new();
		const string JSON = """{"a":[1,"é<"],"b":null}""";

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Json, JSON, indented: indented).ConfigureAwait(true);

		TransformStepsHost.AssertJson(JSON, JsonNode.Parse(result.Text!));
		Assert.Equal(indented, result.Text!.Contains('\n', StringComparison.Ordinal));
		Assert.Equal(Encoding.UTF8.GetByteCount(result.Text), result.ByteCount);
	}

	[Fact]
	public async Task Format_Xml_WritesAttributesTextAndRepeatedElements()
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(
			TransformFormat.Xml,
			"""{"order":{"@id":"7","line":[{"@sku":"a","#text":"2"},{"@sku":"b","#text":3}],"note":"<x a=\"1\">&"}}""").ConfigureAwait(true);

		XElement expected = XElement.Parse("""<order id="7"><line sku="a">2</line><line sku="b">3</line><note>&lt;x a="1"&gt;&amp;</note></order>""");
		Assert.True(XNode.DeepEquals(expected, XDocument.Parse(result.Text!).Root), result.Text);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Format_XmlWithARootName_PutsTheValueInsideIt(bool indented)
	{
		using TransformStepsHost host = new();

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Xml, """{"a":"1","b":"2"}""", xmlRootName: "doc", indented: indented).ConfigureAwait(true);

		Assert.True(XNode.DeepEquals(XElement.Parse("<doc><a>1</a><b>2</b></doc>"), XDocument.Parse(result.Text!).Root), result.Text);
		Assert.Equal(indented, result.Text!.TrimEnd().Contains("\n  <a>", StringComparison.Ordinal));
	}

	// Names from input must not become markup, and U+0000 is not a character of XML 1.0 (section 2.2).
	[Theory]
	[InlineData("""{"a":"1","b":"2"}""", null)]
	[InlineData("""{"a b":"1"}""", null)]
	[InlineData("""{"a><x":"1"}""", null)]
	[InlineData("""{"a":{"@b=\"1\" c":"1"}}""", null)]
	[InlineData("""{"a":"\u0000"}""", null)]
	[InlineData("""{"a":"1"}""", "r><x")]
	public async Task Format_XmlThatCannotBeWritten_Fails(string json, string? rootName)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.FormatAsync(TransformFormat.Xml, json, xmlRootName: rootName)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Format_ResultOverTheOutputLimit_FailsAndLeavesTheFileAsItWas()
	{
		using TransformStepsHost host = new(static options => options.MaxOutputBytes = 8);
		string path = host.WriteFile("out.json", "old");

		await Assert.ThrowsAsync<StepFailureException>(() => host.FormatAsync(TransformFormat.Json, "\"0123456789\"")).ConfigureAwait(true);
		await Assert.ThrowsAsync<StepFailureException>(() => host.FormatAsync(TransformFormat.Json, "\"0123456789\"", destination: path)).ConfigureAwait(true);

		Assert.Equal("old", await File.ReadAllTextAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true));
		Assert.Single(Directory.GetFileSystemEntries(host.Root));
	}

	// A retried step writes the same file again, so an existing one is replaced.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Format_ToAFile_WritesUtf8WithoutAByteOrderMark(bool exists)
	{
		using TransformStepsHost host = new();
		string path = exists ? host.WriteFile("out.json", "old content that is longer") : Path.Join(host.Root, "out.json");

		TransformFormatResultV1 result = await host.FormatAsync(TransformFormat.Json, "\"ab\"", destination: path).ConfigureAwait(true);

		byte[] written = await File.ReadAllBytesAsync(path, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal("\"ab\""u8.ToArray(), written);
		Assert.Null(result.Text);
		Assert.Equal(path, result.LocalPath);
		Assert.Equal(written.Length, result.ByteCount);
	}

	[Theory]
	[InlineData("outside")]
	[InlineData("traversal")]
	[InlineData("relative")]
	[InlineData("linked-folder")]
	public async Task Format_ToARefusedPath_FailsAndWritesNothing(string kind)
	{
		using TransformStepsHost host = new();
		string path = kind switch
		{
			"outside" => Path.Join(host.Outside, "out.json"),
			"traversal" => Path.Join(host.Root, "..", "outside", "out.json"),
			"relative" => "out.json",
			_ => Path.Join(Directory.CreateSymbolicLink(Path.Join(host.Root, "link"), host.Outside).FullName, "out.json"),
		};

		await Assert.ThrowsAsync<StepFailureException>(() => host.FormatAsync(TransformFormat.Json, "1", destination: path)).ConfigureAwait(true);

		Assert.Empty(Directory.GetFileSystemEntries(host.Outside));
	}

	// A result takes no permission that the file it replaces or the file it comes from did not give
	[Theory]
	[InlineData(null, "600", "600")]
	[InlineData("600", null, "600")]
	[InlineData("644", "600", "600")]
	[InlineData("640", "604", "600")]
	public async Task Convert_ToAFile_GivesNoMoreThanSourceAndReplacedFileAllowed(string? source, string? replaced, string expected)
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		using TransformStepsHost host = new();
		string destination = Path.Join(host.Root, "out.json");
		FileContentV1 content = new("[1]", null);
		if (source is not null)
		{
			string from = host.WriteFile("in.json", "[1]");
			File.SetUnixFileMode(from, (UnixFileMode)Convert.ToInt32(source, 8));
			content = new FileContentV1(null, from);
		}

		if (replaced is not null)
		{
			File.SetUnixFileMode(host.WriteFile("out.json", "old"), (UnixFileMode)Convert.ToInt32(replaced, 8));
		}

		await host.Steps.ConvertV1Async(
			new TransformConvertRequestV1(TransformFormat.Json, TransformFormat.Json, content, DestinationPath: destination),
			TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal((UnixFileMode)Convert.ToInt32(expected, 8), File.GetUnixFileMode(destination));
	}

	[Fact]
	public async Task Format_OverAPrivateFile_KeepsItPrivate()
	{
		if (OperatingSystem.IsWindows())
		{
			Assert.Skip("Windows has no Unix permissions.");
			return;
		}

		using TransformStepsHost host = new();
		string path = host.WriteFile("out.json", "old");
		File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);

		await host.FormatAsync(TransformFormat.Json, "1", destination: path).ConfigureAwait(true);

		Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
	}

	// The temporary file of a write lies beside its target, which for a root is outside every root
	[Theory]
	[InlineData("missing-root")]
	[InlineData("root")]
	[InlineData("folder")]
	public async Task Format_ToARootOrAFolder_FailsBeforeAnythingIsWritten(string kind)
	{
		using TransformStepsHost host = new(static options =>
			options.AllowedRoots.Add(Path.Join(Path.GetDirectoryName(options.AllowedRoots[0]), "missing")));
		string parent = Path.GetDirectoryName(host.Root)!;
		string path = kind switch
		{
			"missing-root" => Path.Join(parent, "missing"),
			"root" => host.Root,
			_ => Directory.CreateDirectory(Path.Join(host.Root, "folder")).FullName,
		};

		StepFailureException failure = await Assert
			.ThrowsAsync<StepFailureException>(() => host.FormatAsync(TransformFormat.Json, "1", destination: path))
			.ConfigureAwait(true);

		Assert.Contains("is a folder or a configured root", failure.Message, StringComparison.Ordinal);
		Assert.False(File.Exists(path));
		Assert.Equal(["allowed", "outside"], Directory.EnumerateFileSystemEntries(parent).Select(Path.GetFileName).Order(StringComparer.Ordinal));
	}
}
