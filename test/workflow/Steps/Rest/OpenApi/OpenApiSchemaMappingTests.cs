// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

using static GoldBull.Workflow.Steps.Rest.OpenApi.OpenApiFixtures;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

// Schemas keep only the keywords the step checks; what is dropped is reported.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiSchemaMappingTests
{
	[Fact]
	public void Import_Input_InlinesReferencesAndKeepsTheSubset()
	{
		OpenApiImportResult result = Import("depot.yaml");

		AssertJson(
			"""
			{"type":"object","properties":{
				"X-Region":{"type":"string","description":"The region."},
				"limit":{"type":"integer","minimum":1,"maximum":100},
				"filter[state]":{"type":"string","enum":["open","closed"]}},
			"required":["X-Region"]}
			""",
			result.Operation("listItems").Input);
		AssertJson(
			"""
			{"type":"object","required":["name"],"properties":{
				"name":{"type":"string","minLength":1},
				"note":{"type":["string","null"]},
				"pin":{"type":"string","writeOnly":true}}}
			""",
			result.Operation("createItem").Input!.Value.GetProperty("properties").GetProperty("body"));
		Assert.Contains(result.Warnings, warning => warning.Contains("pattern", StringComparison.Ordinal));
	}

	[Fact]
	public void Import_Output_IsTheSchemaOfTheSuccessResponse()
	{
		OpenApiImportResult result = Import("depot.yaml");

		JsonElement schema = result.Operation("listItems").Output!.Schema!.Value;
		Assert.Equal("array", schema.GetProperty("type").GetString());
		Assert.True(schema.GetProperty("items").GetProperty("properties").TryGetProperty("id", out _));
		Assert.Null(result.Operation("remove-item").Output);
	}

	[Fact]
	public void Import_AllOfMergesAndOtherCompositionIsLeftUnchecked()
	{
		OpenApiImportResult result = Import("library.json");

		AssertJson(
			"""
			{"type":"object","required":["title"],"properties":{
				"title":{"type":"string"},
				"tags":{"type":"array","items":{"type":"string"}},
				"subtitle":{"type":["string","null"]},
				"isbn":{"type":["string","null"]},
				"cover":{"description":"Hard or soft."},
				"key":{"type":"string","writeOnly":true}},
			"additionalProperties":false}
			""",
			result.Operation("replaceBook").Output!.Schema);
		Assert.Contains(result.Warnings, warning => warning.Contains("oneOf", StringComparison.Ordinal));
		Assert.Contains(result.Warnings, warning => warning.Contains("uniqueItems", StringComparison.Ordinal));
	}

	[Fact]
	public void Import_ReferenceCycles_AreCutAndReported()
	{
		OpenApiImportResult result = Import("references.yaml");

		AssertJson(
			"""{"type":"object","properties":{"children":{"type":"array","items":{}}}}""",
			result.Operation("plant").Input!.Value.GetProperty("properties").GetProperty("body"));
		AssertJson("{}", result.Operation("plant").Output!.Schema);
		AssertJson("""{"type":"object","properties":{"q":{},"r":{}}}""", result.Operation("chain").Input);
		Assert.Contains(result.Warnings, warning => warning.Contains("cycle", StringComparison.Ordinal));
	}

	[Fact]
	public void Import_SchemasNestedDeeperThanTheStepChecks_AreCut()
	{
		string schema = string.Concat(Enumerable.Repeat("""{"type":"array","items":""", 40)) + "{}" + new string('}', 40);

		OpenApiImportResult result = ImportText(Document(Response(schema)));

		Assert.Empty(result.Errors);
		Assert.Contains(result.Warnings, warning => warning.Contains("deep", StringComparison.Ordinal));
	}

	// Through references a schema can be far deeper than the document; what is written still has to load and register.
	[Fact]
	public void Import_ObjectsNestedThroughReferences_AreCutSoThatTheDefinitionRegisters()
	{
		string levels = string.Join(",", Enumerable.Range(0, 40).Select(level =>
			"\"L" + level + "\":{\"type\":\"object\",\"properties\":{\"a\":{\"$ref\":\"#/components/schemas/L" + (level + 1) + "\"}}}"));
		const string first = "{\"$ref\":\"#/components/schemas/L0\"}";
		string document = Document(
			"\"/a\":{\"post\":{\"requestBody\":{\"content\":{\"application/json\":{\"schema\":" + first + "}}},"
				+ "\"responses\":{\"200\":{\"description\":\"d\",\"content\":{\"application/json\":{\"schema\":" + first + "}}}}}}",
			"{\"schemas\":{" + levels + ",\"L40\":{\"type\":\"string\",\"enum\":[\"x\"]}}}");

		OpenApiImportResult result = ImportText(document);

		Assert.Empty(result.Errors);
		Assert.Contains(result.Warnings, warning => warning.Contains("deep", StringComparison.Ordinal));
		new WorkflowWorkerBuilder(new ServiceCollection()).AddRestConnector(result.Definition!);
	}

	// Composition adds no depth to what is written, so only its own limit keeps a long chain off the end of the stack.
	[Fact]
	public void Import_LongChainOfAllOf_IsCutAndReported()
	{
		string levels = string.Join(",", Enumerable.Range(0, 2000).Select(level =>
			"\"C" + level + "\":{\"allOf\":[{\"$ref\":\"#/components/schemas/C" + (level + 1) + "\"}]}"));
		string document = Document(
			Response("""{"$ref":"#/components/schemas/C0"}"""),
			"{\"schemas\":{" + levels + ",\"C2000\":{\"type\":\"object\"}}}");

		OpenApiImportResult result = ImportText(document);

		Assert.Empty(result.Errors);
		Assert.Contains(result.Warnings, warning => warning.Contains("too many nested", StringComparison.Ordinal));
	}

	[Fact]
	public void Import_SchemaOver64KiB_IsDropped()
	{
		string names = string.Join(",", Enumerable.Range(0, 3000).Select(index => $"\"property-{index}\":{{\"type\":\"string\"}}"));

		OpenApiImportResult result = ImportText(Document(Response($$$"""{"type":"object","properties":{ {{{names}}} }}""")));

		Assert.Null(Assert.Single(result.Definition!.Operations).Value.Output);
		Assert.Contains(result.Warnings, warning => warning.Contains("64 KiB", StringComparison.Ordinal));
	}

	private static string Response(string schema)
		=> """
			"/a":{"get":{"responses":{"200":{"description":"d","content":{"application/json":{"schema":@}}}}}}
			""".Replace("@", schema, StringComparison.Ordinal);
}
