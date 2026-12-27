// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Workflow.Steps.Transform;

/// <summary>
/// Tests of <c>Transform/Parse</c>. CSV follows RFC 4180. XML attributes read as <c>@name</c>, text beside them as <c>#text</c> and repeated
/// elements as arrays. A document type definition is refused, paths stay below the allowed roots and sizes are UTF-8 bytes.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransformParseTests
{
	private const string SECRET = "content-of-a-file-outside";

	[Fact]
	public async Task Parse_CsvWithAHeader_GivesObjectsOfText()
	{
		using TransformStepsHost host = new();

		// RFC 4180 section 2: quoted fields hold the delimiter, line breaks and doubled quotes.
		TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Csv, "name,note\r\nann,\"a, \"\"b\"\"\r\nc\"\r\nbob,7\r\n").ConfigureAwait(true);

		TransformStepsHost.AssertJson("""[{"name":"ann","note":"a, \"b\"\r\nc"},{"name":"bob","note":"7"}]""", result.Value);
		Assert.Equal(2, result.Count);
	}

	[Fact]
	public async Task Parse_CsvWithoutAHeader_GivesArrays()
	{
		using TransformStepsHost host = new();

		TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Csv, "a; b \r\n", new CsvOptionsV1(";", HasHeader: false, Trim: true)).ConfigureAwait(true);

		TransformStepsHost.AssertJson("""[["a","b"]]""", result.Value);
		Assert.Equal(1, result.Count);
	}

	[Fact]
	public async Task Parse_EmptyCsv_GivesAnEmptyArray()
	{
		using TransformStepsHost host = new();

		TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Csv, string.Empty).ConfigureAwait(true);

		TransformStepsHost.AssertJson("[]", result.Value);
		Assert.Equal(0, result.Count);
	}

	// A header names each column once, and a row that does not fit it would lose or invent data.
	[Theory]
	[InlineData("a,b\r\n1\r\n")]
	[InlineData("a,b\r\n1,2,3\r\n")]
	[InlineData("a,a\r\n1,2\r\n")]
	[InlineData("a\r\n\"open\r\n")]
	public async Task Parse_CsvThatCannotBecomeObjects_Fails(string text)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Csv, text)).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("")]
	[InlineData(";;")]
	[InlineData("\"")]
	public async Task Parse_CsvWithAnUnusableDelimiter_Fails(string delimiter)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Csv, "a\r\n1\r\n", new CsvOptionsV1(delimiter))).ConfigureAwait(true);
	}

	[Theory]
	[InlineData("""{"a":[1,2.5,true,null,"x"]}""", 1)]
	[InlineData("[1,2,3]", 3)]
	[InlineData("null", 0)]
	[InlineData("\"text\"", 1)]
	public async Task Parse_Json_GivesTheValueAndItsCount(string text, int count)
	{
		using TransformStepsHost host = new();

		TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Json, text).ConfigureAwait(true);

		TransformStepsHost.AssertJson(text, result.Value);
		Assert.Equal(count, result.Count);
	}

	[Theory]
	[InlineData("{")]
	[InlineData("")]
	[InlineData("""{"a":1,"a":2}""")]
	public async Task Parse_InvalidJson_Fails(string text)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Json, text)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Parse_JsonNestedTooDeeply_Fails()
	{
		using TransformStepsHost host = new();
		string text = new string('[', 100_000) + new string(']', 100_000);

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Json, text)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Parse_Xml_MapsAttributesTextAndRepeatedElements()
	{
		using TransformStepsHost host = new();
		const string XML = """
			<?xml version="1.0"?>
			<order id="7">
				<line sku="a">2</line>
				<line sku="b">3</line>
				<note>a &lt; b <![CDATA[& c]]></note>
			</order>
			""";

		TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Xml, XML).ConfigureAwait(true);

		TransformStepsHost.AssertJson(
			"""{"order":{"@id":"7","line":[{"@sku":"a","#text":"2"},{"@sku":"b","#text":"3"}],"note":"a < b & c"}}""",
			result.Value);
		Assert.Equal(1, result.Count);
	}

	// XML 1.0 section 2.8 (document type declaration) and 4.2.2 (external entities): none is read, expanded or fetched.
	[Theory]
	[InlineData("<!DOCTYPE a><a/>")]
	[InlineData("<!DOCTYPE a [<!ENTITY x \"yyyyyyyyyy\"><!ENTITY y \"&x;&x;&x;&x;&x;&x;&x;&x;\">]><a>&y;</a>")]
	[InlineData("<!DOCTYPE a [<!ENTITY x SYSTEM \"SECRET_URI\">]><a>&x;</a>")]
	[InlineData("<!DOCTYPE a [<!ENTITY % x SYSTEM \"SECRET_URI\"> %x;]><a/>")]
	[InlineData("<!DOCTYPE a SYSTEM \"SECRET_URI\"><a/>")]
	public async Task Parse_XmlWithADocumentTypeDefinition_FailsWithoutReadingIt(string xml)
	{
		ArgumentNullException.ThrowIfNull(xml);
		using TransformStepsHost host = new();
		string secretFile = Path.Join(host.Outside, "secret.txt");
		await File.WriteAllTextAsync(secretFile, SECRET, TestContext.Current.CancellationToken).ConfigureAwait(true);
		string text = xml.Replace("SECRET_URI", new Uri(secretFile).AbsoluteUri, StringComparison.Ordinal);

		StepFailureException exception = await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Xml, text)).ConfigureAwait(true);

		Assert.DoesNotContain(SECRET, exception.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("<a><b></a>")]
	[InlineData("<a/><b/>")]
	[InlineData("<a>&undefined;</a>")]
	[InlineData("")]
	public async Task Parse_InvalidXml_Fails(string xml)
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Xml, xml)).ConfigureAwait(true);
	}

	// Well within the input limit, so only a depth limit can stop it before the stack does.
	[Fact]
	public async Task Parse_XmlNestedTooDeeply_Fails()
	{
		using TransformStepsHost host = new();
		StringBuilder xml = new StringBuilder().Insert(0, "<a>", 100_000).Insert(300_000, "</a>", 100_000);

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Xml, xml.ToString())).ConfigureAwait(true);
	}

	// Four characters, six UTF-8 bytes: the limit counts bytes.
	[Theory]
	[InlineData("\"éé\"", 6, true)]
	[InlineData("\"éé\"", 5, false)]
	public async Task Parse_InputLimit_CountsUtf8Bytes(string text, int limit, bool accepted)
	{
		using TransformStepsHost host = new(options => options.MaxInputBytes = limit);

		if (accepted)
		{
			TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Json, text).ConfigureAwait(true);
			Assert.Equal(1, result.Count);
		}
		else
		{
			await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Json, text)).ConfigureAwait(true);
		}
	}

	[Fact]
	public async Task Parse_ResultOverTheOutputLimit_Fails()
	{
		using TransformStepsHost host = new(static options => options.MaxOutputBytes = 20);

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Csv, "name\r\nalexandra\r\nbartholomew\r\n")).ConfigureAwait(true);
	}

	// The output limit applies to what is returned, so a selection can take a small part of a larger source.
	[Fact]
	public async Task Parse_Select_ReturnsThePartAndCountsIt()
	{
		using TransformStepsHost host = new(static options => options.MaxOutputBytes = 20);

		TransformParseResultV1 result = await host.ParseAsync(TransformFormat.Csv, "name,note\r\nann,aaaaaaaaaaaaaaaa\r\nbob,b\r\n", select: "[].name").ConfigureAwait(true);

		TransformStepsHost.AssertJson("""["ann","bob"]""", result.Value);
		Assert.Equal(2, result.Count);
	}

	[Fact]
	public async Task Parse_InvalidSelect_Fails()
	{
		using TransformStepsHost host = new();

		await Assert.ThrowsAsync<StepFailureException>(() => host.ParseAsync(TransformFormat.Json, "{}", select: "[")).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Parse_FileBelowAnAllowedRoot_IsRead(bool byteOrderMark)
	{
		using TransformStepsHost host = new();
		string path = host.WriteFile("data.json", byteOrderMark ? "\uFEFF[1]" : "[1]");

		TransformParseResultV1 result = await host.Steps.ParseV1Async(
			new TransformParseRequestV1(TransformFormat.Json, new FileContentV1(null, path)), TestContext.Current.CancellationToken).ConfigureAwait(true);

		TransformStepsHost.AssertJson("[1]", result.Value);
	}

	[Fact]
	public async Task Parse_FileOverTheInputLimit_Fails()
	{
		using TransformStepsHost host = new(static options => options.MaxInputBytes = 4);
		string path = host.WriteFile("data.json", "[1,2,3]");

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.ParseV1Async(
			new TransformParseRequestV1(TransformFormat.Json, new FileContentV1(null, path)), TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	// The file outside exists and holds valid JSON, so only the path check can refuse it.
	[Theory]
	[InlineData("outside")]
	[InlineData("traversal")]
	[InlineData("relative")]
	[InlineData("link")]
	[InlineData("missing")]
	public async Task Parse_RefusedOrMissingFile_Fails(string kind)
	{
		using TransformStepsHost host = new();
		string outsideFile = Path.Join(host.Outside, "data.json");
		await File.WriteAllTextAsync(outsideFile, "[1]", TestContext.Current.CancellationToken).ConfigureAwait(true);
		string path = kind switch
		{
			"outside" => outsideFile,
			"traversal" => Path.Join(host.Root, "..", "outside", "data.json"),
			"relative" => "data.json",
			"link" => File.CreateSymbolicLink(Path.Join(host.Root, "link.json"), outsideFile).FullName,
			_ => Path.Join(host.Root, "missing.json"),
		};

		await Assert.ThrowsAsync<StepFailureException>(() => host.Steps.ParseV1Async(
			new TransformParseRequestV1(TransformFormat.Json, new FileContentV1(null, path)), TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	[Fact]
	public async Task Parse_CancelledToken_IsNotTurnedIntoAFailure()
	{
		using TransformStepsHost host = new();
		using CancellationTokenSource source = new();
		await source.CancelAsync().ConfigureAwait(true);

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => host.Steps.ParseV1Async(
			new TransformParseRequestV1(TransformFormat.Json, new FileContentV1("[1]", null)), source.Token)).ConfigureAwait(true);
	}
}
