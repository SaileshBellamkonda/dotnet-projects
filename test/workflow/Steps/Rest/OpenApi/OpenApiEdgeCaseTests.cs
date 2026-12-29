// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;

using static GoldBull.Workflow.Steps.Rest.OpenApi.OpenApiFixtures;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

// The less usual shapes of a document: what is kept of each and what is reported.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiEdgeCaseTests
{
	[Fact]
	public void Import_YamlScalars_KeepTheirMeaning()
	{
		byte[] document = [.. Encoding.UTF8.Preamble, .. Bytes("scalars.yaml")];

		JsonElement properties = Assert.Single(ImportBytes(document).Definition!.Operations).Value.Input!.Value
			.GetProperty("properties").GetProperty("body").GetProperty("properties");

		AssertJson("""{"type":"integer","minimum":-2,"maximum":1500,"enum":[1,2]}""", properties.GetProperty("on"));
		AssertJson("""{"type":"string","enum":["1","true","null","yes","+5",".5"]}""", properties.GetProperty("off"));
		AssertJson("""{"type":["boolean","null"]}""", properties.GetProperty("any"));
	}

	[Theory]
	[InlineData("""{"not":{"type":"string"},"title":"T"}""", """{"title":"T"}""", "not")]
	[InlineData("""{"anyOf":[{"type":"string"},{"type":"integer"}]}""", "{}", "anyOf")]
	[InlineData("""{"allOf":[{"type":"string","maxLength":3}]}""", """{"type":"string","maxLength":3}""", null)]
	[InlineData("""{"allOf":[{"type":"string"},{"type":"integer"}]}""", "{}", "allOf")]
	[InlineData("""{"allOf":[{"properties":{"a":{}},"required":["a"]},{"properties":{"a":{"type":"string"}},"required":["b"]}],"required":["c"],"properties":{"c":{}}}""",
		"""{"type":"object","properties":{"c":{},"a":{}},"required":["a","c"]}""", null)]
	[InlineData("""{"oneOf":[{"type":["string","integer"]},{"type":"null"}]}""", """{"type":["integer","string","null"]}""", null)]
	[InlineData("""{"oneOf":[{"type":"string","enum":["a"]},{"type":"null"}]}""", """{"type":["string","null"],"enum":["a",null]}""", null)]
	[InlineData("""{"type":"string","const":"a"}""", """{"type":"string","enum":["a"]}""", null)]
	[InlineData("""{"type":"null"}""", """{"type":"null"}""", null)]
	[InlineData("""{"type":"object","additionalProperties":{"type":"string"}}""", """{"type":"object","additionalProperties":{"type":"string"}}""", null)]
	[InlineData("""{"type":"string","title":"Bearer abcdefgh12345678","minLength":-1}""", """{"type":"string"}""", null)]
	[InlineData("""{"type":"string","enum":["Bearer abcdefgh12345678"]}""", """{"type":"string"}""", "enum")]
	[InlineData("""{"type":"number","exclusiveMinimum":1,"exclusiveMaximum":2,"multipleOf":1}""", """{"type":"number"}""", "exclusiveMaximum")]
	[InlineData("""{"type":"array","minItems":1,"maxItems":2}""", """{"type":"array"}""", "maxItems")]
	[InlineData("""{"type":"object","minProperties":1,"maxProperties":2,"patternProperties":{"a":{}},"x-note":1,"if":{}}""", """{"type":"object"}""", "minProperties")]
	public void Import_SchemaShape_IsWrittenWithTheSubset(string schema, string written, string? warned)
	{
		OpenApiImportResult result = ImportText(Document(
			"""
			"/a":{"get":{"responses":{"200":{"description":"d","content":{"application/json":{"schema":@}}}}}}
			""".Replace("@", schema, StringComparison.Ordinal)).Replace("3.0.3", "3.1.0", StringComparison.Ordinal));

		AssertJson(written, Assert.Single(result.Definition!.Operations).Value.Output!.Schema);
		if (warned is not null)
		{
			Assert.Contains(result.Warnings, warning => warning.Contains(warned, StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData("""{"name":"q","in":"query","content":{"application/json":{"schema":{}}}}""", "content type")]
	[InlineData("""{"name":"a b","in":"query","schema":{}}""", "name")]
	[InlineData("""{"name":"id","in":"header","schema":{}}""", "name")]
	[InlineData("""{"name":"bad header","in":"header","schema":{}}""", "header")]
	[InlineData("""{"name":"Accept","in":"header","schema":{}}""", "header")]
	[InlineData("""{"name":"o","in":"query","schema":{"type":"object"}}""", "list or an object")]
	[InlineData("""{"$ref":"#/components/parameters/none"}""", "reference")]
	public void Import_ParameterThatCannotBeAnArgument_IsLeftOutAlone(string parameter, string warned)
	{
		OpenApiImportResult result = ImportText(Document(
			"""
			"/a/{id}":{"get":{"parameters":[{"name":"id","in":"path","required":true,"schema":{"type":"string"}},@],"responses":{}}}
			""".Replace("@", parameter, StringComparison.Ordinal)));

		RestOperationDefinition operation = Assert.Single(result.Definition!.Operations).Value;
		Assert.Null(operation.Query);
		Assert.Null(operation.Headers);
		Assert.Contains(result.Warnings, warning => warning.Contains(warned, StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("""{"get":{"operationId":"x","responses":{}}}""", """{"parameters":[{"name":"a b","in":"query","required":true,"schema":{}}],"get":{"operationId":"y","responses":{}}}""", "left out")]
	[InlineData("""{"get":{"operationId":"x","responses":{}}}""", """{"get":{"operationId":"y","parameters":[{"name":"q","in":"query","schema":{}}],"requestBody":{"$ref":"#/components/requestBodies/none"},"responses":{}}}""", "request body")]
	[InlineData("""{"get":{"operationId":"x","responses":{}}}""", """{"$ref":"#/components/pathItems/none"}""", "path")]
	public void Import_OperationThatCannotBeRead_IsReportedAndTheOthersStay(string first, string second, string warned)
	{
		OpenApiImportResult result = ImportText(Document($"\"/a\":{first},\"/b\":{second}"));

		Assert.Contains("x", result.Definition!.Operations.Keys);
		Assert.Contains(result.Warnings, warning => warning.Contains(warned, StringComparison.Ordinal));
	}

	// The path needs a parameter the document does not declare, so the loader refuses the operation.
	[Fact]
	public void Import_OperationTheLoaderRefuses_IsReportedAndTheOthersStay()
	{
		OpenApiImportResult result = ImportText(Document(
			"""
			"/a/{id}":{"get":{"operationId":"lost","responses":{}}},"/":{"get":{"operationId":"root","responses":{}}},"/b":{"get":{"responses":{}}}
			"""));

		Assert.Equal("get-b", Assert.Single(result.Definition!.Operations).Key);
		Assert.Contains(result.Warnings, warning => warning.Contains("'lost' is left out", StringComparison.Ordinal));
		Assert.Contains(result.Warnings, warning => warning.Contains("'root' is left out", StringComparison.Ordinal));
	}

	[Fact]
	public void Import_ArgumentsSchemaOver64KiB_LeavesTheBodyUncheckedOrTheOperationOut()
	{
		string names = string.Join(",", Enumerable.Range(0, 3000).Select(index => "\"property-" + index + "\":{\"type\":\"string\"}"));
		string large = "{\"type\":\"object\",\"properties\":{" + names + "}}";
		string parameters = string.Join(",", Enumerable.Range(0, 70).Select(index =>
			"{\"name\":\"q" + index + "\",\"in\":\"query\",\"description\":\"" + new string('d', 1000) + "\",\"schema\":{}}"));

		OpenApiImportResult result = ImportText(Document(
			"\"/a\":{\"post\":{\"operationId\":\"body\",\"requestBody\":{\"content\":{\"application/problem+json\":{\"schema\":" + large + "}}},\"responses\":{}}},"
				+ "\"/b\":{\"get\":{\"operationId\":\"many\",\"parameters\":[" + parameters + "],\"responses\":{}}}"));

		(string name, RestOperationDefinition operation) = Assert.Single(result.Definition!.Operations);
		Assert.Equal("body", name);
		AssertJson("""{"type":"object","properties":{"body":{}}}""", operation.Input);
		Assert.Contains(result.Warnings, warning => warning.Contains("'many' is left out", StringComparison.Ordinal));
	}

	[Fact]
	public void Import_DocumentWithMoreThanTheDefinitionHolds_AsksForAFilter()
	{
		string description = new('d', 1000);
		string parameters = string.Join(",", Enumerable.Range(0, 40).Select(index =>
			"{\"name\":\"q" + index + "\",\"in\":\"query\",\"description\":\"" + description + "\",\"schema\":{}}"));
		string paths = string.Join(",", Enumerable.Range(0, 30).Select(index => "\"/p" + index + "\":{\"get\":{\"parameters\":[" + parameters + "],\"responses\":{}}}"));

		OpenApiImportResult result = ImportText(Document(paths));

		Assert.Contains("1 MiB", Assert.Single(result.Errors), StringComparison.Ordinal);
	}

	[Fact]
	public void Import_MoreOperationsThanOneConnectorHolds_IsRefused()
	{
		string paths = string.Join(",", Enumerable.Range(0, 1001).Select(index => "\"/p" + index + "\":{\"get\":{\"responses\":{}}}"));

		Assert.Contains("1000", Assert.Single(ImportText(Document(paths), "/*").Errors), StringComparison.Ordinal);
	}

	[Fact]
	public void Import_LongAndEqualNames_AreCutAndNumbered()
	{
		string name = new('n', 200);
		string paths = string.Join(",", Enumerable.Range(0, 3).Select(index => "\"/p" + index + "\":{\"get\":{\"operationId\":\"" + name + "\",\"responses\":{}}}"));

		OpenApiImportResult result = ImportText(Document(paths));

		Assert.Equal([new string('n', 128), new string('n', 122) + "-2", new string('n', 122) + "-3"], result.Definition!.Operations.Keys.Order(StringComparer.Ordinal).OrderByDescending(key => key.Length));
	}

	[Fact]
	public void Import_Webhooks_AreReported()
	{
		OpenApiImportResult result = ImportText(
			"""{"openapi":"3.1.0","info":{"title":"t","version":"1"},"paths":{"/a":{"get":{"responses":{}}}},"webhooks":{"w":{"post":{"responses":{}}}},"components":{"securitySchemes":{"t":{"type":"mutualTLS"}}}}""");

		Assert.Contains(result.Warnings, warning => warning.Contains("webhooks", StringComparison.Ordinal));
		Assert.Contains("no connection setting", Assert.Single(result.AuthenticationHints), StringComparison.Ordinal);
	}
}
