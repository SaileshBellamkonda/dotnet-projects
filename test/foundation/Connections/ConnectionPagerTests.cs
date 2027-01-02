// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Connections.Paging;
using GoldBull.Connections.Pipeline;
using GoldBull.Json.JmesPath;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Connections;

/// <summary>Tests the reading of paged lists. The service is a handler behind the request checks of a connection, so that nothing is sent anywhere.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectionPagerTests : IDisposable
{
	private const string BASE = "https://crm.example.com/api/";

	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public ConnectionPagerTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	public void Dispose() => _limit.Dispose();

	// The next offset is the number of items read; a page shorter than the page size ends the list.
	[Fact]
	public async Task Offset_AsksForTheItemsNotYetRead()
	{
		using Service service = new(static number => Page(number == 3 ? "[5]" : $"[{(number * 2) - 1},{number * 2}]"));

		PagedResult result = await ReadAsync(service, new PagedRequest
		{
			Path = "things?limit=2",
			Style = PagingStyle.Offset,
			ParameterName = "offset",
			PageSize = 2,
		});

		Assert.Equal([1, 2, 3, 4, 5], Numbers(result));
		Assert.Equal(3, result.Pages);
		Assert.False(result.Truncated);
		Assert.Equal([BASE + "things?limit=2", BASE + "things?limit=2&offset=2", BASE + "things?limit=2&offset=4"], service.Addresses);
	}

	// Without a page size only an empty page ends the list; a number in the path is where the counting starts.
	[Theory]
	[InlineData(PagingStyle.PageNumber, "things", "things?page=2", "things?page=3")]
	[InlineData(PagingStyle.PageNumber, "things?page=0", "things?page=1", "things?page=2")]
	[InlineData(PagingStyle.Offset, "things?page=10", "things?page=11", "things?page=12")]
	public async Task NumberedStyles_CountOnFromThePathUntilAnEmptyPage(PagingStyle style, string path, string second, string third)
	{
		using Service service = new(static number => Page(number == 3 ? """{"items":[]}""" : """{"items":[7]}"""));

		PagedResult result = await ReadAsync(service, new PagedRequest { Path = path, Style = style, ParameterName = "page", ItemsExpression = "items" });

		Assert.Equal([7, 7], Numbers(result));
		Assert.Equal([BASE + path, BASE + second, BASE + third], service.Addresses);
		Assert.False(result.Truncated);
	}

	[Theory]
	[InlineData("""{"items":[2],"next":null}""")]
	[InlineData("""{"items":[2],"next":""}""")]
	[InlineData("""{"items":[2]}""")]
	public async Task Cursor_SendsTheCursorUntilThereIsNone(string last)
	{
		using Service service = new(number => Page(number == 1 ? """{"items":[1],"next":"a b&c"}""" : last));

		PagedResult result = await ReadAsync(service, Cursor());

		Assert.Equal([1, 2], Numbers(result));
		Assert.Equal([BASE + "things?q=x", BASE + "things?q=x&cursor=a%20b%26c"], service.Addresses);
		Assert.False(result.Truncated);
	}

	// A relative link, an absolute one and one with a quoted name in the expression.
	[Theory]
	[InlineData("more?p=2", "more?p=2")]
	[InlineData("/api/more?p=2", "more?p=2")]
	[InlineData("https://crm.example.com/api/more?p=2", "more?p=2")]
	public async Task NextLink_FollowsTheLinkOfTheBody(string link, string expected)
	{
		using Service service = new(number => Page(number == 1 ? $$"""{"value":[1],"@odata.nextLink":"{{link}}"}""" : """{"value":[2]}"""));

		PagedResult result = await ReadAsync(service, new PagedRequest
		{
			Path = "things",
			Style = PagingStyle.NextLink,
			ItemsExpression = "value",
			NextExpression = """
				"@odata.nextLink"
				""",
		});

		Assert.Equal([1, 2], Numbers(result));
		Assert.Equal([BASE + "things", BASE + expected], service.Addresses);
	}

	[Theory]
	[InlineData("<more?p=2>; rel=\"next\"")]
	[InlineData("<https://crm.example.com/api/more?p=2>;REL=NEXT")]
	[InlineData("<first>; rel=\"prev\"; title=\"a, <b>; rel=next\", <more?p=2>; title=x; rel=\"last next\"")]
	public async Task LinkHeader_FollowsTheNextRelation(string header)
	{
		using Service service = new(number => number == 1 ? Page("[1]", header) : Page("[2]", "<things>; rel=\"prev\""));

		PagedResult result = await ReadAsync(service, new PagedRequest { Path = "things", Style = PagingStyle.LinkHeader });

		Assert.Equal([1, 2], Numbers(result));
		Assert.Equal([BASE + "things", BASE + "more?p=2"], service.Addresses);
	}

	// Another host, port or scheme, a path outside the base path, and a link already followed stop the reading before anything is sent there.
	[Theory]
	[InlineData("https://evil.example.com/api/things?p=2")]
	[InlineData("//evil.example.com/api/things")]
	[InlineData("https://crm.example.com:8443/api/things")]
	[InlineData("http://crm.example.com/api/things")]
	[InlineData("https://user@crm.example.com/api/things")]
	[InlineData("/other/things")]
	[InlineData("../things")]
	[InlineData("things")]
	[InlineData("http://[")]
	public async Task ALinkThatLeavesTheConnectionOrRepeats_Fails(string link)
	{
		using Service service = new(_ => Page("""{"items":[1],"next":""" + JsonSerializer.Serialize(link) + "}"));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(
			() => ReadAsync(service, new PagedRequest { Path = "things", Style = PagingStyle.NextLink, ItemsExpression = "items", NextExpression = "next" }));

		Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		_ = Assert.Single(service.Addresses);
	}

	[Fact]
	public async Task ACursorThatComesAgain_Fails()
	{
		using Service service = new(static _ => Page("""{"items":[1],"next":"same"}"""));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => ReadAsync(service, Cursor()));

		Assert.Equal(ConnectionFailureReason.RequestRefused, exception.Reason);
		Assert.Equal(2, service.Addresses.Count);
	}

	// Each cap stops the reading and says so; a list that ends exactly at a cap is complete.
	[Theory]
	[InlineData(2, null, null, 2, 2, 4, true)]
	[InlineData(null, 3, null, 2, 2, 3, true)]
	[InlineData(null, 4, null, 2, 2, 4, true)]
	[InlineData(null, null, 48L, 2, 2, 4, true)]
	[InlineData(null, null, 30L, 2, 1, 2, true)]
	[InlineData(null, null, 5L, 1, 0, 0, true)]
	[InlineData(3, 6, 1000L, 3, 3, 6, false)]
	public async Task ACap_StopsAndMarksTheResultTruncated(int? maxPages, int? maxItems, long? maxBytes, int sends, int pages, int items, bool truncated)
	{
		// Each of the first two pages has 24 bytes, the third and last one 22
		using Service service = new(static number => Page(number < 3 ? $$"""{"items":[1,2],"next":{{number}}}""" : """{"items":[1,2],"n":""}"""));

		PagedResult result = await ReadAsync(service, Cursor() with { MaxPages = maxPages, MaxItems = maxItems, MaxTotalBytes = maxBytes });

		Assert.Equal(sends, service.Addresses.Count);
		Assert.Equal(pages, result.Pages);
		Assert.Equal(items, result.Items.Count);
		Assert.Equal(truncated, result.Truncated);
	}

	// A page is bounded in bytes only, so the items past the limit are not copied out of it.
	[Theory]
	[InlineData(null)]
	[InlineData("items")]
	public async Task APageWithFarMoreItemsThanAllowed_CopiesOnlyThoseReturned(string? expression)
	{
		string list = "[" + string.Join(',', Enumerable.Repeat("1", 20_000)) + "]";
		using Service service = new(_ => Page(expression is null ? list : $$"""{"items":{{list}}}"""));
		PagedRequest request = Cursor() with { ItemsExpression = expression, MaxItems = 2 };
		_ = await ReadAsync(service, request);

		long before = GC.GetAllocatedBytesForCurrentThread();
		PagedResult result = await ReadAsync(service, request);
		long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

		Assert.Equal(2, result.Items.Count);
		Assert.True(result.Truncated);
		// The expression engine copies what it selects once, which the second bound leaves room for
		Assert.InRange(allocated, 0, expression is null ? 1_000_000 : 4_000_000);
	}

	[Theory]
	[InlineData(HttpStatusCode.Unauthorized, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.Forbidden, ConnectionFailureReason.Unauthorized)]
	[InlineData(HttpStatusCode.NotFound, ConnectionFailureReason.Rejected)]
	[InlineData(HttpStatusCode.Found, ConnectionFailureReason.Rejected)]
	public async Task APageWithoutSuccess_FailsWithItsStatus(HttpStatusCode status, ConnectionFailureReason reason)
	{
		using Service service = new(number => number == 1 ? Page("""{"items":[1],"next":2}""") : new HttpResponseMessage(status));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => ReadAsync(service, Cursor()));

		Assert.Equal(reason, exception.Reason);
		Assert.Equal((int)status, exception.StatusCode);
		Assert.Equal(1, exception.PagesRead);
	}

	[Theory]
	[InlineData("not json", "items")]
	[InlineData("""{"items":{"a":1}}""", "items")]
	[InlineData("""{"items":[1]}""", null)]
	[InlineData("""{"items":[1],"next":true}""", "items")]
	[InlineData("""{"items":"x"}""", "length(missing)")]
	public async Task APageThatCannotBeRead_FailsAsRejected(string body, string? items)
	{
		using Service service = new(_ => Page(body));

		ConnectionException exception = await Assert.ThrowsAsync<ConnectionException>(() => ReadAsync(service, Cursor() with { ItemsExpression = items }));

		Assert.Equal(ConnectionFailureReason.Rejected, exception.Reason);
		Assert.Equal(200, exception.StatusCode);
	}

	[Theory]
	[InlineData("")]
	[InlineData("""{"other":1}""")]
	[InlineData("\uFEFF{\"items\":[]}")]
	public async Task APageWithoutItems_IsAnEmptyList(string body)
	{
		using Service service = new(_ => Page(body));

		PagedResult result = await ReadAsync(service, Cursor());

		Assert.Empty(result.Items);
		Assert.False(result.Truncated);
	}

	[Fact]
	public async Task EveryPage_CarriesTheHeadersOfTheRequest()
	{
		using Service service = new(static number => Page(number == 1 ? """{"items":[1],"next":2}""" : """{"items":[2]}"""));

		_ = await ReadAsync(service, Cursor() with { Headers = new Dictionary<string, string> { ["X-Tenant"] = "a" } });

		Assert.Equal(["a", "a"], service.Tenants);
	}

	[Theory]
	[InlineData(PagingStyle.Offset, null, null, null)]
	[InlineData(PagingStyle.PageNumber, null, null, null)]
	[InlineData(PagingStyle.Cursor, "next", null, null)]
	[InlineData(PagingStyle.Cursor, null, "cursor", null)]
	[InlineData(PagingStyle.NextLink, null, null, null)]
	[InlineData(PagingStyle.LinkHeader, null, null, 0)]
	[InlineData((PagingStyle)99, null, null, null)]
	public async Task ARequestThatCannotBeFollowed_IsRefusedBeforeAnythingIsSent(PagingStyle style, string? next, string? parameter, int? maxPages)
	{
		using Service service = new(static _ => Page("[]"));

		_ = await Assert.ThrowsAnyAsync<ArgumentException>(
			() => ReadAsync(service, new PagedRequest { Path = "things", Style = style, NextExpression = next, ParameterName = parameter, MaxPages = maxPages }));

		Assert.Empty(service.Addresses);
	}

	// Through the registration: every page is authenticated by the pipeline of the connection.
	[Fact]
	public async Task TheRegisteredPager_ReadsThroughTheClientOfTheConnection()
	{
		using TokenServer server = new(static (_, number) => TokenServer.Response("200 OK", "[1]", number == 1 ? "Link: <things?p=2>; rel=next" : "X-Last: 1"));
		using ConnectionHost host = new(new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
		{
			["Connections:crm:Type"] = "http",
			["Connections:crm:BaseAddress"] = server.Address.GetLeftPart(UriPartial.Authority) + "/api/",
			["Connections:crm:Network:AllowLoopback"] = "true",
			["Connections:crm:Auth:Kind"] = "Bearer",
			["Connections:crm:Auth:Token"] = "abc",
		});

		PagedResult result = await host.Services.GetRequiredService<IConnectionPager>()
			.ReadAllAsync("crm", stepName: null, new PagedRequest { Path = "things", Style = PagingStyle.LinkHeader }, _limit.Token);

		Assert.Equal([1, 1], Numbers(result));
		Assert.All(server.Requests, static request => Assert.Contains("Authorization: Bearer abc", request, StringComparison.Ordinal));
	}

	private static PagedRequest Cursor() =>
		new() { Path = "things?q=x", Style = PagingStyle.Cursor, ItemsExpression = "items", NextExpression = "next", ParameterName = "cursor" };

	private static int[] Numbers(PagedResult result) => [.. result.Items.Select(static item => item.GetInt32())];

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The response owns the content, and the pager disposes it.")]
	private static HttpResponseMessage Page(string body, string? link = null)
	{
		HttpResponseMessage response = new(HttpStatusCode.OK) { Content = new StringContent(body) };
		if (link is not null)
		{
			_ = response.Headers.TryAddWithoutValidation("Link", link);
		}

		return response;
	}

	private async Task<PagedResult> ReadAsync(Service service, PagedRequest request) =>
		await new ConnectionPager(service, new JmesPathEngine()).ReadAllAsync("crm", stepName: null, request, _limit.Token).ConfigureAwait(true);

	// The service and, as the provider of its client, the request checks that every client of a connection has.
	private sealed class Service : HttpMessageHandler, IConnectionHttpClientProvider
	{
		private readonly Func<int, HttpResponseMessage> _answer;
		private readonly HttpClient _client;

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client holds the handler; neither owns a connection.")]
		public Service(Func<int, HttpResponseMessage> answer)
		{
			_answer = answer;
			ConnectionDefinition connection = new() { Name = "crm", Type = "http", Settings = new Dictionary<string, string>() };
			_client = new HttpClient(new RequestCheckHandler(connection, new Uri(BASE)) { InnerHandler = this }, disposeHandler: false) { BaseAddress = new Uri(BASE) };
		}

		public List<string> Addresses { get; } = [];

		public List<string> Tenants { get; } = [];

		public ValueTask<HttpClient> GetClientAsync(string connectionName, string? stepName, CancellationToken cancellationToken) => ValueTask.FromResult(_client);

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Assert.Equal(HttpMethod.Get, request.Method);
			Addresses.Add(request.RequestUri!.AbsoluteUri);
			if (request.Headers.TryGetValues("X-Tenant", out IEnumerable<string>? tenants))
			{
				Tenants.AddRange(tenants);
			}

			return Task.FromResult(_answer(Addresses.Count));
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				_client.Dispose();
			}

			base.Dispose(disposing);
		}
	}
}
