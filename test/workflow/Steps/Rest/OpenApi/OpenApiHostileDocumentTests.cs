// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using static GoldBull.Workflow.Steps.Rest.OpenApi.OpenApiFixtures;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

// A document is hostile input: each limit is met while it is read, and nothing but the document is read.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiHostileDocumentTests
{
	[Fact]
	public void Import_BillionLaughs_IsRefusedAtTheFirstAnchor() => AssertRefusedQuickly(Bytes("laughs.yaml"), "anchor");

	[Theory]
	[InlineData("x: &a 1\ny: 2")]
	[InlineData("x: *a")]
	[InlineData("x: &a [1]")]
	[InlineData("x: &a {y: 1}")]
	public void Import_AnyAnchorOrAlias_IsRefused(string yaml) => AssertRefusedQuickly(Encoding.UTF8.GetBytes(yaml), "anchor");

	[Theory]
	[InlineData("{\"a\":", "[", "]", "}")]
	[InlineData("a: ", "[", "]", "")]
	[InlineData("a: ", "{a: ", "}", "")]
	[InlineData("a:\n ", "- ", "", "1")]
	public void Import_HundredThousandLevels_IsRefusedForItsDepth(string start, string open, string close, string end)
		=> AssertRefusedQuickly(
			Encoding.UTF8.GetBytes(start + string.Concat(Enumerable.Repeat(open, 100_000)) + string.Concat(Enumerable.Repeat(close, 100_000)) + end),
			"64");

	[Theory]
	[InlineData(63, false)]
	[InlineData(64, true)]
	public void Import_Nesting_IsLimitedTo64(int arrays, bool refused)
	{
		string nested = new string('[', arrays) + new string(']', arrays);

		foreach (string document in (string[])[$$"""{"x":{{nested}}}""", "x: " + nested])
		{
			Assert.Equal(refused, ImportText(document).Errors.Any(error => error.Contains("nested", StringComparison.Ordinal)));
		}
	}

	[Theory]
	[InlineData("{\"x\":[", "1,", "1]}")]
	[InlineData("x: [", "1,", "1]")]
	public void Import_MoreThan200000Values_IsRefused(string start, string value, string end)
		=> AssertRefusedQuickly(Encoding.UTF8.GetBytes(start + string.Concat(Enumerable.Repeat(value, 200_000)) + end), "200000");

	[Fact]
	public void Import_MoreThan10MiB_IsRefused()
		=> AssertRefusedQuickly(Encoding.UTF8.GetBytes("x: " + new string('a', (10 * 1024 * 1024) + 1)), "10 MiB");

	// Levels of references that double: 2 to the 40th nodes if nothing counted them.
	[Fact]
	public void Import_ReferencesThatDoubleAtEveryLevel_StopAtTheBudget()
	{
		IEnumerable<string> levels = Enumerable.Range(0, 30).Select(level =>
			"""
			"L#":{"type":"object","properties":{"a":{"$ref":"#/components/schemas/L+"},"b":{"$ref":"#/components/schemas/L+"}}}
			""".Replace("\"L#\"", "\"L" + level + "\"", StringComparison.Ordinal).Replace("L+", "L" + (level + 1), StringComparison.Ordinal));
		string document = Document(
			"""
			"/a":{"get":{"responses":{"200":{"description":"d","content":{"application/json":{"schema":{"$ref":"#/components/schemas/L0"}}}}}}}
			""",
			$$"""{"schemas":{ {{string.Join(",", levels)}},"L30":{"type":"string"} } }""");

		// A Debug build on a shared runner spends the node budget in about 12 seconds.
		AssertRefusedQuickly(Encoding.UTF8.GetBytes(document), "100000", TimeSpan.FromSeconds(60));
	}

	// One long text on a schema that 20000 properties reference: 80 GiB to read if only nodes were counted.
	[Theory]
	[InlineData("""{"type":"string","description":"@"}""")]
	[InlineData("""{"type":"string","title":"@"}""")]
	[InlineData("""{"type":"string","enum":["@"]}""")]
	[InlineData("""{"type":"object","properties":{"@":{"type":"string"}}}""")]
	public void Import_LongTextReferencedOften_StopsAtTheTextBudget(string schema)
	{
		ArgumentNullException.ThrowIfNull(schema);
		string big = schema.Replace("@", new string('a', 4 * 1024 * 1024), StringComparison.Ordinal);
		string uses = string.Join(",", Enumerable.Range(0, 20_000).Select(use => $$"""
			"p{{use}}":{"$ref":"#/components/schemas/Big"}
			"""));
		string document = Document(
			"""
			"/a":{"get":{"responses":{"200":{"description":"d","content":{"application/json":{"schema":{"$ref":"#/components/schemas/Root"}}}}}}}
			""",
			$$"""{"schemas":{"Root":{"type":"object","properties":{ {{uses}} } },"Big":{{big}}} }""");

		AssertRefusedQuickly(Encoding.UTF8.GetBytes(document), "32 million", TimeSpan.FromSeconds(60));
	}

	// The reader builds the address of a reference at every use, so a long name is not followed.
	[Theory]
	[InlineData(512, false)]
	[InlineData(513, true)]
	public void Import_LongReference_IsNotFollowed(int length, bool refused)
	{
		// The length is that of the whole reference, '#/components/schemas/' included.
		string name = new('a', length - "#/components/schemas/".Length);
		string document = Document(
			"""
			"/a":{"get":{"responses":{"200":{"description":"d","content":{"application/json":{"schema":{"$ref":"#/components/schemas/@"}}}}}}}
			""".Replace("@", name, StringComparison.Ordinal),
			"""{"schemas":{"@":{"type":"string"}}}""".Replace("@", name, StringComparison.Ordinal));

		OpenApiImportResult result = ImportText(document);

		Assert.Empty(result.Errors);
		Assert.Equal(refused, result.Warnings.Any(warning => warning.Contains("512", StringComparison.Ordinal)));
	}

	[Theory]
	[InlineData("")]
	[InlineData("{")]
	[InlineData("[1]")]
	[InlineData("just words")]
	[InlineData("a: [")]
	[InlineData("a: 1\n---\nb: 2")]
	[InlineData("a: 1\na: 2")]
	[InlineData("{\"a\":1,\"a\":2}")]
	[InlineData("? [1]\n: 2")]
	[InlineData("{\"swagger\":\"2.0\",\"paths\":{}}")]
	[InlineData("openapi: 3.2.0\ninfo: {title: t, version: '1'}\npaths: {}")]
	[InlineData("openapi: 3.0.3\ninfo: {title: t, version: '1'}\npaths: {}")]
	public void Import_WhatIsNoUsableDocument_ReturnsAnErrorAndNoDefinition(string document)
	{
		OpenApiImportResult result = ImportText(document);

		Assert.NotEmpty(result.Errors);
		Assert.Null(result.Definition);
		Assert.Null(result.Document);
	}

	[Fact]
	public void Import_BytesThatAreNotUtf8_ReturnAnError()
		=> Assert.NotEmpty(ImportBytes([(byte)'a', (byte)':', (byte)' ', 0xC3, 0x28]).Errors);

	[Theory]
	[InlineData("")]
	[InlineData("a b")]
	[InlineData("RestPublished")]
	public void Import_NameNoConnectorCanHave_ReturnsAnError(string name)
	{
		using MemoryStream stream = new(Bytes("depot.yaml"));

		Assert.NotEmpty(OpenApiConnectorImporter.Import(stream, new OpenApiImportOptions { Name = name }).Errors);
	}

	// The references point at a file that exists and at a listener that would accept: neither is opened.
	[Fact]
	public async Task Import_ExternalReferences_ReadNeitherTheFileNorTheAddress()
	{
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		string file = Path.GetTempFileName();
		try
		{
			await File.WriteAllTextAsync(file, """{"Item":{"type":"object","properties":{"zq9external":{"type":"string"}}}}""", TestContext.Current.CancellationToken).ConfigureAwait(true);
			string url = $"http://{listener.LocalEndpoint}/schemas.json";
			string[] targets = [new Uri(file).AbsoluteUri + "#/Item", file.Replace("\\", "/", StringComparison.Ordinal) + "#/Item", url + "#/Item", url];
			string document = Document(string.Join(",", targets.Select((target, index) =>
				"""
				"/e#":{"post":{"operationId":"e#","parameters":[{"$ref":"@"}],"requestBody":{"content":{"application/json":{"schema":{"$ref":"@"}}}},"responses":{"200":{"$ref":"@"}}}}
				""".Replace("\"/e#", "\"/e" + index, StringComparison.Ordinal).Replace("\"e#\"", "\"e" + index + "\"", StringComparison.Ordinal).Replace("@", target, StringComparison.Ordinal)))
				+ ",\"/whole\":{\"$ref\":\"" + url + "#/path\"}");

			OpenApiImportResult result = ImportText(document);

			Assert.Empty(result.Errors);
			Assert.DoesNotContain("zq9external", result.Document, StringComparison.Ordinal);
			Assert.Contains(result.Warnings, warning => warning.Contains("reference", StringComparison.Ordinal));
			Assert.False(listener.Pending());
		}
		finally
		{
			File.Delete(file);
		}
	}

	// The reader looks a reference up by its section of use and its last part, whatever the text says: only the plain
	// form of a component is left for it, and between components only within one section.
	[Theory]
	[InlineData("parameters", "A", "#/components/schemas/A", "schemas", "A", "{\"type\":\"string\"}")]
	[InlineData("requestBodies", "A", "#/components/schemas/A", "schemas", "A", "{\"type\":\"string\"}")]
	[InlineData("schemas", "A", "#/components/schemas/B/properties/A", "schemas", "B", "{\"properties\":{\"A\":{\"type\":\"string\"}}}")]
	[InlineData("schemas", "A", "#/x-elsewhere/A", "schemas", "B", "{\"type\":\"string\"}")]
	public void Import_ReferenceTheReaderWouldReadAsAnother_IsNotFollowed(
		string section, string name, string reference, string otherSection, string otherName, string other)
	{
		string entry = "\"" + name + "\":{\"$ref\":\"" + reference + "\"}";
		string second = "\"" + otherName + "\":" + other;
		string components = section == otherSection
			? "{\"" + section + "\":{" + entry + "," + second + "}}"
			: "{\"" + section + "\":{" + entry + "},\"" + otherSection + "\":{" + second + "}}";
		string use = section switch
		{
			"parameters" => "\"parameters\":[{\"$ref\":\"#/components/parameters/A\"}],\"responses\":{}",
			"requestBodies" => "\"requestBody\":{\"$ref\":\"#/components/requestBodies/A\"},\"responses\":{}",
			_ => "\"responses\":{\"200\":{\"description\":\"d\",\"content\":{\"application/json\":{\"schema\":{\"$ref\":\"#/components/schemas/A\"}}}}}",
		};

		OpenApiImportResult result = ImportText(Document("\"/a\":{\"get\":{" + use + "}}", components));

		Assert.Empty(result.Errors);
		Assert.Contains(result.Warnings, warning => warning.Contains("reference", StringComparison.Ordinal));
	}

	private static void AssertRefusedQuickly(byte[] document, string reason, TimeSpan? limit = null)
	{
		Stopwatch watch = Stopwatch.StartNew();

		OpenApiImportResult result = ImportBytes(document);

		Assert.True(watch.Elapsed < (limit ?? TimeSpan.FromSeconds(10)), watch.Elapsed.ToString());
		Assert.Contains(reason, Assert.Single(result.Errors), StringComparison.Ordinal);
		Assert.Null(result.Definition);
	}
}
