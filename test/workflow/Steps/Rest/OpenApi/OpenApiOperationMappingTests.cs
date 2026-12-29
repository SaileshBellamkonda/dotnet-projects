// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using static GoldBull.Workflow.Steps.Rest.OpenApi.OpenApiFixtures;

namespace GoldBull.Workflow.Steps.Rest.OpenApi;

// Which operations are taken, what they are called, and where their parameters and bodies go.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class OpenApiOperationMappingTests
{
	[Fact]
	public void Import_Depot_HasAnOperationForEachOfTheDocument()
	{
		OpenApiImportResult result = Import("depot.yaml");

		Assert.Empty(result.Errors);
		RestConnectorDefinition definition = result.Definition!;
		Assert.Equal(("depot", 1, "http", "Depot", "An invented warehouse API."),
			(definition.Name, definition.Version, definition.ConnectionType, definition.Title, definition.Description));
		Assert.Equal(["createItem", "get-items-itemId", "listItems", "remove-item"], definition.Operations.Keys.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void Import_Parameters_GoToTheirPlaceAsArguments()
	{
		RestOperationDefinition list = Import("depot.yaml").Operation("listItems");

		Assert.Equal(("GET", "items", "List items", "Lists the items of a region."), (list.Method, list.Path, list.Label, list.Description));
		Assert.Equal(["filter[state]={filter[state]}", "limit={limit}"], list.Query!.Select(pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal));
		Assert.Equal("X-Region={X-Region}", Assert.Single(list.Headers!.Select(pair => $"{pair.Key}={pair.Value}")));
		Assert.Null(list.Body);
		RestOperationDefinition get = Import("depot.yaml").Operation("get-items-itemId");
		Assert.Equal(("GET", "items/{itemId}"), (get.Method, get.Path));
	}

	[Fact]
	public void Import_JsonBody_IsOneArgument()
	{
		RestOperationDefinition create = Import("depot.yaml").Operation("createItem");

		Assert.Equal(("POST", "body"), (create.Method, create.Body));
		Assert.Equal(["X-Region", "body"], create.Input!.Value.GetProperty("required").EnumerateArray().Select(name => name.GetString()));
	}

	[Fact]
	public void Import_ParameterNamedAsTheBody_GivesTheBodyAnotherName()
	{
		RestOperationDefinition replace = Import("library.json").Operation("replaceBook");

		Assert.Equal(("PUT", "books/{bookId}", "requestBody"), (replace.Method, replace.Path, replace.Body));
		Assert.Equal("{body}", replace.Query!["body"]);
	}

	[Theory]
	[InlineData("listItems", "listItems")]
	[InlineData("*Item*", "createItem,listItems")]
	[InlineData("/items", "createItem,listItems")]
	[InlineData("/items/*", "get-items-itemId,remove-item")]
	[InlineData("/items/{itemId}", "get-items-itemId,remove-item")]
	public void Import_Patterns_SelectByOperationIdOrPath(string pattern, string names)
	{
		OpenApiImportResult result = Import("depot.yaml", pattern);

		Assert.Empty(result.Errors);
		Assert.Equal(names, string.Join(',', result.Definition!.Operations.Keys.Order(StringComparer.Ordinal)));
	}

	[Fact]
	public void Import_PatternThatMatchesNothing_ReturnsAnError() => Assert.NotEmpty(Import("depot.yaml", "nothing").Errors);

	[Theory]
	[InlineData(100, null, 100)]
	[InlineData(101, null, 0)]
	[InlineData(101, "/p*", 101)]
	public void Import_MoreThan100Operations_NeedAFilter(int operations, string? pattern, int imported)
	{
		string document = Document(string.Join(",", Enumerable.Range(0, operations).Select(index =>
			"\"/p" + index + """
			":{"get":{"responses":{"200":{"description":"d"}}}}
			""")));

		OpenApiImportResult result = ImportText(document, pattern is null ? [] : [pattern]);

		Assert.Equal(imported, result.Definition?.Operations.Count ?? 0);
		Assert.Equal(imported == 0, result.Errors.Count > 0);
	}

	[Fact]
	public void Import_NamesThatCollide_AreMadeUnique()
	{
		string document = Document(
			"""
			"/a":{"get":{"operationId":"do it","responses":{}},"put":{"operationId":"do-it","responses":{}},"post":{"operationId":"do.it","responses":{}}}
			""");

		Assert.Equal(["do-it", "do-it-2", "do-it-3"], ImportText(document).Definition!.Operations.Keys.Order(StringComparer.Ordinal));
	}

	[Theory]
	[InlineData("uploadRequired", false)]
	[InlineData("withCookie", false)]
	[InlineData("traceIt", false)]
	[InlineData("secretPath", false)]
	[InlineData("uploadOptional", true)]
	[InlineData("search", true)]
	public void Import_WhatCannotBeExpressed_IsLeftOutAndReported(string operation, bool kept)
	{
		OpenApiImportResult result = Import("unsupported.yaml");

		Assert.Equal(kept, result.Definition!.Operations.ContainsKey(operation));
		Assert.Contains(result.Warnings, warning => !kept == warning.Contains("left out", StringComparison.Ordinal) || kept);
	}

	[Fact]
	public void Import_ParametersTheStepCannotOrMustNotSend_AreLeftOut()
	{
		RestOperationDefinition search = Import("unsupported.yaml").Operation("search");

		Assert.Null(search.Headers);
		Assert.Equal("pageToken", Assert.Single(search.Query!).Key);
		Assert.Equal(["pageToken"], search.Input!.Value.GetProperty("properties").EnumerateObject().Select(property => property.Name));
	}
}
