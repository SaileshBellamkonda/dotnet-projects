// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Nodes;

using GoldBull.Connections;

using static GoldBull.Workflow.Steps.Rest.RestStepsServer;

namespace GoldBull.Workflow.Steps.Rest;

// Paging goes through the pipeline styles; the step caps and redacts what the pager gathers.
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RestOperationPagingTests
{
	private const string MARKER = "zq9markersecret";

	[Theory]
	[InlineData(PagingStyle.Offset)]
	[InlineData(PagingStyle.PageNumber)]
	[InlineData(PagingStyle.Cursor)]
	[InlineData(PagingStyle.LinkHeader)]
	[InlineData(PagingStyle.NextLink)]
	public async Task Run_EachStyle_GathersTheItemsOfEveryPage(PagingStyle style)
	{
		using RestStepsHost host = new();
		host.Server.Respond = request => Page(host, style, Number(request));

		JsonNode result = await host.RunAsync(Paged(style));

		Assert.Equal("""{"status":200,"body":[1,2,3],"pages":2,"truncated":false}""", result.ToJsonString());
		Assert.Equal(2, host.Server.Requests.Count);
	}

	[Theory]
	[InlineData(1, 100, "[1,2]", 1)]
	[InlineData(10, 1, "[1]", 1)]
	public async Task Run_PageOrItemLimit_MarksTheResultTruncated(int maxPages, int maxItems, string items, int pages)
	{
		using RestStepsHost host = new();
		host.Server.Respond = request => Page(host, PagingStyle.Cursor, Number(request));
		RestOperationDefinition operation = Paged(PagingStyle.Cursor);

		JsonNode result = await host.RunAsync(operation with { Paging = operation.Paging! with { MaxPages = maxPages, MaxItems = maxItems } });

		Assert.Equal($$"""{"status":200,"body":{{items}},"pages":{{pages}},"truncated":true}""", result.ToJsonString());
	}

	[Fact]
	public async Task Run_Select_ReadsTheGatheredItems()
	{
		using RestStepsHost host = new();
		host.Server.Respond = request => Page(host, PagingStyle.Cursor, Number(request));

		JsonNode result = await host.RunAsync(Paged(PagingStyle.Cursor) with { Output = new RestOutputDefinition { Select = "{ n: length(body), s: status }" } });

		Assert.Equal("""{"n":3,"s":200}""", result["body"]!.ToJsonString());
	}

	[Theory]
	[InlineData("500 Internal Server Error", typeof(RestOperationTransientException))]
	[InlineData("403 Forbidden", typeof(RestOperationException))]
	[InlineData("404 Not Found", typeof(RestOperationException))]
	public async Task Run_LaterPageThatFails_FailsByItsStatusAlone(string status, Type expected)
	{
		using RestStepsHost host = new();
		host.Server.Respond = request => Number(request) == 1 ? Page(host, PagingStyle.Cursor, 1) : Answer($$"""{"m":"{{MARKER}}"}""", status);
		RestOperationDefinition operation = Paged(PagingStyle.Cursor) with
		{
			Errors = new Dictionary<string, RestErrorMapping> { ["404"] = new() { Outcome = RestErrorOutcome.Empty, Message = "m" } },
		};

		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => host.RunAsync(operation)).ConfigureAwait(true);
		Assert.Equal(expected, failure.GetType());
		Assert.DoesNotContain(MARKER, failure.ToString(), StringComparison.Ordinal);
	}

	// "empty" says that there is no list at all, which only the first page can say: later, items were already read.
	[Fact]
	public async Task Run_FirstPageMappedToEmpty_SucceedsWithANullBody()
	{
		using RestStepsHost host = new();
		host.Server.Respond = static _ => Answer("{}", "404 Not Found");
		RestOperationDefinition operation = Paged(PagingStyle.Cursor) with
		{
			Errors = new Dictionary<string, RestErrorMapping> { ["404"] = new() { Outcome = RestErrorOutcome.Empty } },
		};

		JsonNode result = await host.RunAsync(operation);

		Assert.Equal("""{"status":404,"body":null,"pages":0,"truncated":false}""", result.ToJsonString());
	}

	[Fact]
	public async Task Run_NextLinkToAnotherOrigin_Fails()
	{
		using RestStepsHost host = new();
		using RestStepsServer other = new();
		host.Server.Respond = _ => Answer($$"""{"data":[1],"next":"{{other.Address}}v1"}""");

		await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(Paged(PagingStyle.NextLink))).ConfigureAwait(true);

		Assert.Empty(other.Requests);
	}

	[Fact]
	public async Task Run_ItemThatEchoesTheSecret_IsRedacted()
	{
		using RestStepsHost host = new(("Auth:Kind", "Bearer"), ("Auth:Token", MARKER));
		host.Server.Respond = static _ => Answer($$"""{"data":[{"v":"{{MARKER}}","{{MARKER}}":1}]}""");

		JsonNode result = await host.RunAsync(Paged(PagingStyle.Cursor));

		Assert.DoesNotContain(MARKER, result.ToJsonString(), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Run_ItemsOverTheSizeSetting_Fail()
	{
		using RestStepsHost host = new(("MaxResponseBytes", "300"));
		host.Server.Respond = request => Answer($$$"""{"data":["{{{new string('a', 200)}}}"],"meta":{"next":"{{{Number(request)}}}"}}""");

		RestOperationException failure = await Assert.ThrowsAsync<RestOperationException>(() => host.RunAsync(Paged(PagingStyle.Cursor))).ConfigureAwait(true);

		Assert.Contains("size", failure.Message, StringComparison.Ordinal);
	}

	// The page a request asks for, counted from 1.
	private static int Number(ServedRequest request)
	{
		int at = request.Target.IndexOf("p=", StringComparison.Ordinal);
		int value = at < 0 ? -1 : int.Parse(request.Target.AsSpan(at + 2).ToString().Split('&')[0], CultureInfo.InvariantCulture);
		return value switch { -1 or 0 => 1, _ => 2 };
	}

	private static string Page(RestStepsHost host, PagingStyle style, int number)
	{
		string items = number == 1 ? "[1,2]" : "[3]";
		string next = number > 1 ? "null" : style == PagingStyle.NextLink ? $"\"{host.Server.Address}v1?p=2\"" : "\"2\"";
		string[] headers = style == PagingStyle.LinkHeader && number == 1 ? [$"Link: <{host.Server.Address}v1?p=2>; rel=\"next\""] : [];
		return Answer($$"""{"data":{{items}},"meta":{"next":{{next}}},"next":{{next}}}""", "200 OK", headers);
	}

	private static RestOperationDefinition Paged(PagingStyle style) => new()
	{
		Method = "GET",
		Path = "v1",
		Paging = new RestPagingDefinition
		{
			Style = style,
			Items = "data",
			Next = style == PagingStyle.NextLink ? "next" : "meta.next",
			Parameter = "p",
			PageSize = style is PagingStyle.Offset or PagingStyle.PageNumber ? 2 : null,
			MaxPages = 10,
			MaxItems = 100,
		},
	};
}
