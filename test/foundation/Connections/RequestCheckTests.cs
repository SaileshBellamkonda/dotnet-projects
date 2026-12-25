// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

using GoldBull.Connections.Pipeline;

namespace GoldBull.Connections;

/// <summary>Tests which requests of a connection are passed on and which are refused before anything else sees them.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RequestCheckTests : IDisposable
{
	private const string BASE = "https://crm.example.com/api/";

	private readonly CancellationTokenSource _limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RequestCheckTests() => _limit.CancelAfter(TimeSpan.FromSeconds(20));

	public void Dispose() => _limit.Dispose();

	[Theory]
	[InlineData(BASE, "items")]
	[InlineData(BASE, "items/1;v=2")]
	[InlineData(BASE, "projects/group%2Fproject/issues")]
	[InlineData(BASE, "files/a%20b%25c")]
	[InlineData(BASE, "items?q=../x&r=%2E%2E")]
	[InlineData(BASE, "..items/items..")]
	[InlineData(BASE, "")]
	[InlineData(BASE, "https://crm.example.com/api")]
	[InlineData(BASE, "HTTPS://CRM.EXAMPLE.COM:443/api/items")]
	[InlineData("https://crm.example.com/api", "")]
	[InlineData("https://crm.example.com/api", "https://crm.example.com/api/items")]
	[InlineData("https://crm.example.com", "items")]
	[InlineData("http://[::1]:8080/a%20b/", "http://[::1]:8080/a%20b/items")]
	public async Task Send_WithinTheConnection_IsPassedOn(string baseAddress, string path)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, baseAddress);
		using HttpRequestMessage request = new(HttpMethod.Get, new Uri(path, UriKind.RelativeOrAbsolute));

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(1, stub.Calls);
	}

	// A step builds its address with ConnectionRequestUri; these are what reaches the handler from one that did not, or from a next link of a service.
	[Theory]
	[InlineData(BASE, "https://evil.example.com/api/items")]
	[InlineData(BASE, "https://crm.example.com.evil.example/api/items")]
	[InlineData(BASE, "https://crm.example.com./api/items")]
	[InlineData(BASE, "//evil.example.com/api/items")]
	[InlineData(BASE, "http://crm.example.com/api/items")]
	[InlineData(BASE, "http://crm.example.com:443/api/items")]
	[InlineData(BASE, "https://crm.example.com:8443/api/items")]
	[InlineData(BASE, "https://user:password@crm.example.com/api/items")]
	[InlineData(BASE, "https://crm.example.com@evil.example.com/api/items")]
	[InlineData(BASE, "https://user@crm.example.com/api/items")]
	[InlineData(BASE, "/items")]
	[InlineData(BASE, "../items")]
	[InlineData(BASE, "https://crm.example.com/")]
	[InlineData(BASE, "https://crm.example.com/apix/items")]
	[InlineData(BASE, "https://crm.example.com/API/items")]
	[InlineData("https://crm.example.com/api", "items")]
	[InlineData(BASE, "a%2F..%2Fb")]
	[InlineData(BASE, "a%2f%2e%2e")]
	[InlineData(BASE, "%2E%2E%2Fadmin")]
	[InlineData(BASE, "a/..;/b")]
	[InlineData(BASE, "a/..%3Bx=1/b")]
	[InlineData(BASE, "a%2F.%3F")]
	[InlineData(BASE, "a%5C..%5Cb")]
	[InlineData(BASE, "a/..%20/b")]
	[InlineData(BASE, "a/..%00/b")]
	[InlineData(BASE, "%252E%252E%252Fadmin")]
	[InlineData(BASE, "a%252F..%252Fb")]
	[InlineData(BASE, "a%25252525")]
	public async Task Send_OutsideTheConnection_IsRefused(string baseAddress, string path)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, baseAddress);

		await AssertRefusedAsync(client, stub, () => new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.RelativeOrAbsolute)));
	}

	// Read as a relative reference, a base path that starts with two slashes would name another host and leave no base path at all.
	[Fact]
	public async Task Send_BelowABasePathThatStartsWithTwoSlashes_KeepsTheBasePath()
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, "https://crm.example.com//api/");

		await AssertRefusedAsync(client, stub, static () => new HttpRequestMessage(HttpMethod.Get, new Uri("https://crm.example.com/admin")));
		using HttpResponseMessage response = await client.GetAsync(new Uri("https://crm.example.com//api/items"), _limit.Token);

		Assert.Equal(1, stub.Calls);
	}

	// An address made with the canonicalization of the parser switched off is sent as it is written.
	[Theory]
	[InlineData("https://crm.example.com/api/../admin")]
	[InlineData("https://crm.example.com/api/a\\..\\b")]
	[InlineData("https://crm.example.com/api/x HTTP/1.1")]
	[InlineData("https://crm.example.com/api/items?q=a b")]
	[InlineData("https://crm.example.com/api/a\r\nHost: evil.example.com")]
	public async Task Send_OfAnAddressThatWasNotCanonicalized_IsRefused(string address)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE);
		Uri written = new(address, new UriCreationOptions { DangerousDisablePathAndQueryCanonicalization = true });

		await AssertRefusedAsync(client, stub, () => new HttpRequestMessage(HttpMethod.Get, written));
	}

	[Theory]
	[InlineData("GET", "issues")]
	[InlineData("get", "issues/1/comments?sort=a")]
	[InlineData("POST", "issues/")]
	[InlineData("GET", "projects/group%2Fproject/x")]
	[InlineData("GET", "my%20folder/1")]
	public async Task Send_WithinTheLimits_IsPassedOn(string method, string path)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE, Limited);
		using HttpRequestMessage request = new(new HttpMethod(method), new Uri(path, UriKind.Relative));

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(1, stub.Calls);
	}

	// A prefix is matched segment by segment and as it is written: what a server might read as the prefix, but is spelled otherwise, is refused.
	[Theory]
	[InlineData("DELETE", "issues/1")]
	[InlineData("PATCH", "issues/1")]
	[InlineData("GET", "")]
	[InlineData("GET", "users")]
	[InlineData("GET", "issuesx")]
	[InlineData("GET", "Issues")]
	[InlineData("GET", "users/issues")]
	[InlineData("GET", "issues%2F1")]
	[InlineData("GET", "issues;x/1")]
	[InlineData("GET", "projects/group/project")]
	[InlineData("GET", "projects/other%2Fproject")]
	[InlineData("GET", "issues%252F..%252Fusers")]
	[InlineData("GET", "issues/%252e%252e/users")]
	public async Task Send_OutsideTheLimits_IsRefused(string method, string path)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE, Limited);

		await AssertRefusedAsync(client, stub, () => new HttpRequestMessage(new HttpMethod(method), new Uri(path, UriKind.Relative)));
	}

	// TRACE answers with the request, credentials and all; CONNECT opens a tunnel to wherever it names.
	[Theory]
	[InlineData("TRACE")]
	[InlineData("track")]
	[InlineData("CONNECT")]
	public async Task Send_OfAMethodThatNoConnectionPermits_IsRefused(string method)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE, new() { ["Limits:AllowedMethods:0"] = method });

		await AssertRefusedAsync(client, stub, () => new HttpRequestMessage(new HttpMethod(method), new Uri("items", UriKind.Relative)));
	}

	[Theory]
	[InlineData("Host", false)]
	[InlineData("host", false)]
	[InlineData("X-HTTP-Method-Override", false)]
	[InlineData("X-HTTP-Method", false)]
	[InlineData("x-method-override", false)]
	[InlineData("X_HTTP_Method_Override", false)]
	[InlineData("X-HTTP-Method-Override", true)]
	[InlineData("X-Original-URL", false)]
	[InlineData("X-Rewrite-URL", false)]
	[InlineData("X-Rewrite-URL", true)]
	[InlineData("X-Api-Key", false)]
	[InlineData("x-api-key", false)]
	[InlineData("X_Api_Key", false)]
	[InlineData("X-Api-Key", true)]
	public async Task Send_WithAHeaderTheCallerMayNotSet_IsRefused(string header, bool onTheContent)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE, new(Limited) { ["Auth:Kind"] = "apikey", ["Auth:Header"] = "X-Api-Key" });

		await AssertRefusedAsync(client, stub, () =>
		{
			HttpRequestMessage request = new(HttpMethod.Get, new Uri("issues", UriKind.Relative)) { Content = new StringContent("{}") };
			Assert.True((onTheContent ? (System.Net.Http.Headers.HttpHeaders)request.Content.Headers : request.Headers).TryAddWithoutValidation(header, "Zq9Mark"));
			return request;
		});
	}

	[Fact]
	public async Task Send_WithAHostAsADefaultHeader_IsRefused()
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE);
		client.DefaultRequestHeaders.Host = "evil.example.com";

		await AssertRefusedAsync(client, stub, static () => new HttpRequestMessage(HttpMethod.Get, new Uri("items", UriKind.Relative)));
	}

	// Without a method limit there is nothing the method header could get around, and a connection that sends no API key header has no name to keep.
	[Theory]
	[InlineData("X-HTTP-Method-Override")]
	[InlineData("X-Api-Key")]
	[InlineData("Authorization")]
	public async Task Send_WithAHeaderThatNothingForbids_IsPassedOn(string header)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE, new() { ["Auth:Kind"] = "ApiKey", ["Auth:QueryParameter"] = "key" });
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("items", UriKind.Relative));
		_ = request.Headers.TryAddWithoutValidation(header, "value");

		using HttpResponseMessage response = await client.SendAsync(request, _limit.Token);

		Assert.Equal(1, stub.Calls);
	}

	// A setting that is read as no limit would permit everything, so what cannot be read stops the connection.
	// A header that replaces the path would leave the base path as well, so it is refused without any limit.
	[Theory]
	[InlineData("X-Original-URL")]
	[InlineData("X-Rewrite-URL")]
	public async Task Send_WithAPathOverrideAndNoLimit_IsRefused(string header)
	{
		using Stub stub = new();
		using HttpClient client = Client(stub, BASE);

		await AssertRefusedAsync(client, stub, () =>
		{
			HttpRequestMessage request = new(HttpMethod.Get, new Uri("items", UriKind.Relative));
			_ = request.Headers.TryAddWithoutValidation(header, "/admin");
			return request;
		});
	}

	[Theory]
	[InlineData("Limits", "GET")]
	[InlineData("Limits:AllowedMethods", "GET")]
	[InlineData("Limits:AllowedMethods", "")]
	[InlineData("Limits:AllowedMethods:first", "GET")]
	[InlineData("Limits:AllowedMethods:0", " ")]
	[InlineData("Limits:AllowedMethod:0", "GET")]
	[InlineData("Limits:AllowedPathPrefixes", "issues")]
	[InlineData("Limits:AllowedPathPrefixes:0", "")]
	[InlineData("Limits:AllowedPathPrefixes:0", "a/../b")]
	[InlineData("Limits:AllowedPathPrefixes:0", "a?b=1")]
	[InlineData("Limits:AllowedPathPrefixes:0", "//evil.example.com")]
	[InlineData("Limits:AllowedPathPrefixes:0", "https://evil.example.com/api/issues")]
	public void Create_WithALimitThatCannotBeRead_Fails(string key, string value)
	{
		ConnectionDefinition connection = Connection(new() { [key] = value });

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new RequestCheckHandler(connection, new Uri(BASE)));

		Assert.Contains("'crm'", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("evil.example.com", exception.ToString(), StringComparison.Ordinal);
	}

	// A key is whatever was typed, so a secret pasted into one is not repeated.
	[Theory]
	[InlineData("Limits:zq9mark")]
	[InlineData("Limits:zq9mark:0")]
	[InlineData("Limits:AllowedMethods:zq9mark")]
	[InlineData("Limits:AllowedPathPrefixes:0:zq9mark")]
	public void Create_WithAnUnknownLimitKey_DoesNotRepeatIt(string key)
	{
		ConnectionDefinition connection = Connection(new() { [key] = "GET" });

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new RequestCheckHandler(connection, new Uri(BASE)));

		Assert.Contains("'Limits", exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("zq9mark", exception.ToString(), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("/api/")]
	[InlineData("ftp://crm.example.com/")]
	[InlineData("https://zq9mark@crm.example.com/api/")]
	public void Create_WithABaseAddressThatCannotBeUsed_Fails(string address)
	{
		Uri written = new(address, UriKind.RelativeOrAbsolute);

		InvalidOperationException exception = Assert.Throws<InvalidOperationException>(() => new RequestCheckHandler(Connection([]), written));

		Assert.DoesNotContain("zq9mark", exception.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("example.com", exception.ToString(), StringComparison.Ordinal);
	}

	private static Dictionary<string, string> Limited => new(StringComparer.Ordinal)
	{
		["Limits:AllowedMethods:0"] = "GET",
		["Limits:AllowedMethods:1"] = "post",
		["Limits:AllowedPathPrefixes:0"] = "/issues/",
		["Limits:AllowedPathPrefixes:1"] = "projects/group%2Fproject",
		["Limits:AllowedPathPrefixes:2"] = "my folder",
	};

	private static ConnectionDefinition Connection(Dictionary<string, string> settings) => new() { Name = "crm", Type = "http", Settings = settings };

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client disposes the handler.")]
	private static HttpClient Client(Stub stub, string baseAddress, Dictionary<string, string>? settings = null)
	{
		RequestCheckHandler checks = new(Connection(settings ?? []), new Uri(baseAddress)) { InnerHandler = stub };
		return new HttpClient(checks, disposeHandler: true) { BaseAddress = new Uri(baseAddress) };
	}

	// Both ways of sending are refused, nothing reaches the next handler, and the failure names the connection only.
	private async Task AssertRefusedAsync(HttpClient client, Stub stub, Func<HttpRequestMessage> request)
	{
		using HttpRequestMessage first = request();
		using HttpRequestMessage second = request();

		ConnectionException sent = await Assert.ThrowsAsync<ConnectionException>(() => client.SendAsync(first, _limit.Token)).ConfigureAwait(false);
		ConnectionException sentAtOnce = Assert.Throws<ConnectionException>(() => client.Send(second, _limit.Token));

		Assert.Equal((ConnectionFailureReason.RequestRefused, "crm"), (sent.Reason, sent.ConnectionName));
		Assert.Equal(ConnectionFailureReason.RequestRefused, sentAtOnce.Reason);
		Assert.Null(sent.InnerException);
		Assert.Equal("Connection 'crm' failed: RequestRefused.", sent.Message);
		Assert.Equal(0, stub.Calls);
	}

	private sealed class Stub : HttpMessageHandler
	{
		public int Calls { get; private set; }

		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
			Task.FromResult(Send(request, cancellationToken));

		protected override HttpResponseMessage Send(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			Calls++;
			return new HttpResponseMessage(HttpStatusCode.OK);
		}
	}
}
