// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.WebSockets;
using System.Text.Json;

using GoldBull.Web.WorkflowDemo.Orders;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// Both running apps refuse a request that carries the <c>Origin</c> of another site, and still serve their own pages,
/// the circuit of the screens and the control calls of the API.
/// </summary>
[Trait("Category", "Docker")]
[Collection(DemoCollection.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoOriginDockerTests(DemoFixture fixture)
{
	private const string FOREIGN_ORIGIN = "http://evil.example";

	[Fact]
	public async Task ApiControlCall_WithAnotherSitesOrigin_IsRefusedAndLeavesTheInstanceAsItWas()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = await StartWaitingReturnAsync(orders);

		using HttpResponseMessage foreign = await ControlAsync(id, "suspend", FOREIGN_ORIGIN);
		using HttpResponseMessage nullOrigin = await ControlAsync(id, "suspend", "null");

		Assert.Equal(HttpStatusCode.Forbidden, foreign.StatusCode);
		Assert.Equal(HttpStatusCode.Forbidden, nullOrigin.StatusCode);
		// A suspend that had gone through would show within moments; the second test shows how soon.
		await Task.Delay(TimeSpan.FromSeconds(3), TestContext.Current.CancellationToken);
		WorkflowSnapshot? state = await orders.Client.GetStateAsync(id, cancellationToken: TestContext.Current.CancellationToken);
		Assert.Equal(WorkflowStatus.Running, state?.Status);
	}

	[Fact]
	public async Task ApiControlCall_WithoutAnOriginOrWithItsOwn_IsNotRefusedAndTakesEffect()
	{
		using DemoHubDriver orders = new(fixture.Demo, DemoHubs.ORDERS);
		string id = await StartWaitingReturnAsync(orders);
		string own = fixture.Demo.ApiAddress.GetLeftPart(UriPartial.Authority);

		using HttpResponseMessage suspend = await ControlAsync(id, "suspend", origin: null);
		Assert.Equal(HttpStatusCode.Accepted, suspend.StatusCode);
		await orders.UntilStatusAsync(id, WorkflowStatus.Suspended);

		using HttpResponseMessage resume = await ControlAsync(id, "resume", own);
		Assert.Equal(HttpStatusCode.Accepted, resume.StatusCode);
		await orders.UntilStatusAsync(id, WorkflowStatus.Running);
	}

	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	public async Task UiApp_ServesItsOwnScreenAndCircuit_ToItsOwnOrigin(string host)
	{
		string origin = $"http://{host}:{fixture.Demo.UiAddress.Port}";
		CookieContainer cookies = new();
		using HttpClient client = Browser(host, cookies);

		using HttpResponseMessage screen = await client.GetAsync(new Uri("hubs/orders", UriKind.Relative), TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.OK, screen.StatusCode);

		string token = await NegotiateAsync(client, origin);
		using ClientWebSocket socket = Socket(origin, cookies);
		await socket.ConnectAsync(CircuitAddress(host, token), TestContext.Current.CancellationToken);

		Assert.Equal(WebSocketState.Open, socket.State);
	}

	[Theory]
	[InlineData("127.0.0.1")]
	[InlineData("localhost")]
	public async Task UiApp_RefusesTheCircuit_ToAnotherSitesOrigin(string host)
	{
		string origin = $"http://{host}:{fixture.Demo.UiAddress.Port}";
		CookieContainer cookies = new();
		using HttpClient client = Browser(host, cookies);
		using HttpResponseMessage screen = await client.GetAsync(new Uri("hubs/orders", UriKind.Relative), TestContext.Current.CancellationToken);
		Assert.Equal(HttpStatusCode.OK, screen.StatusCode);
		string token = await NegotiateAsync(client, origin);

		using ClientWebSocket socket = Socket(FOREIGN_ORIGIN, cookies);
		await Assert.ThrowsAsync<WebSocketException>(() => socket.ConnectAsync(CircuitAddress(host, token), TestContext.Current.CancellationToken));

		Assert.Equal(HttpStatusCode.Forbidden, socket.HttpStatusCode);
		Assert.NotEqual(WebSocketState.Open, socket.State);
	}

	[Fact]
	public async Task UiApp_RefusesTheNegotiation_ToAnotherSitesOrigin()
	{
		using HttpClient client = Browser("127.0.0.1", new CookieContainer());
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("_blazor/negotiate?negotiateVersion=1", UriKind.Relative));
		request.Headers.Add("Origin", FOREIGN_ORIGIN);

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken);

		Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
	}

	// A browser: it keeps cookies, and asks for the address by the host name it was given.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The client owns the handler and disposes it.")]
	private HttpClient Browser(string host, CookieContainer cookies)
	{
		HttpClientHandler handler = new() { CookieContainer = cookies, UseCookies = true, CheckCertificateRevocationList = true };
		return new HttpClient(handler, disposeHandler: true) { BaseAddress = new Uri($"http://{host}:{fixture.Demo.UiAddress.Port}") };
	}

	private static async Task<string> NegotiateAsync(HttpClient client, string origin)
	{
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri("_blazor/negotiate?negotiateVersion=1", UriKind.Relative));
		request.Headers.Add("Origin", origin);

		using HttpResponseMessage response = await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
		Assert.Equal(HttpStatusCode.OK, response.StatusCode);

		using JsonDocument body = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken).ConfigureAwait(false));
		string? token = body.RootElement.GetProperty("connectionToken").GetString();
		Assert.False(string.IsNullOrEmpty(token));
		return token;
	}

	private static ClientWebSocket Socket(string origin, CookieContainer cookies)
	{
		ClientWebSocket socket = new();
		socket.Options.SetRequestHeader("Origin", origin);
		socket.Options.Cookies = cookies;
		socket.Options.CollectHttpResponseDetails = true;
		return socket;
	}

	private Uri CircuitAddress(string host, string token)
		=> new($"ws://{host}:{fixture.Demo.UiAddress.Port}/_blazor?id={Uri.EscapeDataString(token)}");

	// A body-less post, which needs no preflight when a browser sends it from another site.
	private async Task<HttpResponseMessage> ControlAsync(string id, string action, string? origin)
	{
		using HttpClient client = new() { BaseAddress = fixture.Demo.ApiAddress };
		using HttpRequestMessage request = new(HttpMethod.Post, new Uri($"v1/api/{DemoHubs.ORDERS}/workflows/{id}/{action}", UriKind.Relative));
		if (origin is not null)
		{
			request.Headers.Add("Origin", origin);
		}

		return await client.SendAsync(request, TestContext.Current.CancellationToken).ConfigureAwait(false);
	}

	// A return that waits a day for its parcel, so that it stays running until something acts on it.
	private static async Task<string> StartWaitingReturnAsync(DemoHubDriver orders)
	{
		string id = DemoHubDriver.NewId();
		await orders.StartAsync(ReturnAndRefundWorkflow.NAME, id, new ReturnInput { OrderId = id }).ConfigureAwait(false);
		await orders.UntilStageAsync(id, ReturnAndRefundWorkflow.RECEIVED_EVENT).ConfigureAwait(false);
		return id;
	}
}
