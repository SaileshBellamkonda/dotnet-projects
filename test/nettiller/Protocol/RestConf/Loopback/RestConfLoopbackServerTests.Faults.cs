// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Protocol.RestConf.Loopback;

/// <content>The faults of the server.</content>
public sealed partial class RestConfLoopbackServerTests
{
	/// <summary>
	/// Verifies the faults that damage a response: the request is carried out and the answer is wrong.
	/// </summary>
	[Fact]
	public async Task Fault_DamagedResponses()
	{
		// Arrange
		_server.Faults.Add(RestConfFault.MalformedBody);
		_server.Faults.Add(RestConfFault.WrongContentType);
		_server.Faults.Add(RestConfFault.BodyOfLength(5000));
		_server.Faults.Add(RestConfFault.WrongStatus(202));
		_server.Faults.Add(RestConfFault.Redirect("https://other.invalid/restconf"));
		_server.Faults.Add(RestConfFault.ConnectionFailure);

		// Act
		using HttpResponseMessage malformed = await SendAsync("GET", ETH0);
		using HttpResponseMessage wrongType = await SendAsync("GET", ETH0);
		using HttpResponseMessage large = await SendAsync("GET", ETH0);
		using HttpResponseMessage wrongStatus = await SendAsync("GET", ETH0);
		using HttpResponseMessage redirect = await SendAsync("GET", ETH0);

		// Assert
		string text = await TextAsync(malformed);
		_ = Assert.ThrowsAny<System.Text.Json.JsonException>(() => JsonNode.Parse(text));
		Assert.Equal("text/html", wrongType.Content.Headers.ContentType!.MediaType);
		Assert.Equal(5000, (await TextAsync(large)).Length);
		Assert.Equal(HttpStatusCode.Accepted, wrongStatus.StatusCode);
		Assert.Equal(HttpStatusCode.Found, redirect.StatusCode);
		Assert.Equal("https://other.invalid/restconf", redirect.Headers.Location!.AbsoluteUri);
		_ = await Assert.ThrowsAsync<HttpRequestException>(() => SendAsync("GET", ETH0));
	}

	/// <summary>
	/// Verifies a body that is cut after the headers, and one that only arrives when the clock has moved.
	/// </summary>
	[Fact]
	public async Task Fault_CutAndSlowBodies()
	{
		// Arrange
		_server.Faults.Add(RestConfFault.CutBody);
		_server.Faults.Add(RestConfFault.SlowBody(TimeSpan.FromSeconds(10)));

		// Act
		using HttpRequestMessage cutRequest = new(HttpMethod.Get, new Uri(BASE + ETH0));
		using HttpResponseMessage cut = await _invoker.SendAsync(cutRequest, TestContext.Current.CancellationToken);
		using HttpRequestMessage slowRequest = new(HttpMethod.Get, new Uri(BASE + ETH0));
		using HttpResponseMessage slow = await _invoker.SendAsync(slowRequest, TestContext.Current.CancellationToken);
		Task<string> reading = TextAsync(slow);
		bool early = reading.IsCompleted;
		_time.Advance(TimeSpan.FromSeconds(10));

		// Assert
		_ = await Assert.ThrowsAsync<HttpRequestException>(() => TextAsync(cut));
		Assert.False(early);
		Assert.Contains("eth0", await reading, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the host-meta faults (RFC 8040 section 3.1: exactly one <c>restconf</c> link), and that a fault waits for the request it names.
	/// </summary>
	/// <param name="links">How many links the document holds.</param>
	[Theory]
	[InlineData(0)]
	[InlineData(2)]
	public async Task Fault_HostMetaLinks(int links)
	{
		// Arrange
		_server.Faults.Add(RestConfFault.HostMetaLinks(links), static request => request.RequestUri!.AbsolutePath == "/.well-known/host-meta");

		// Act
		using HttpResponseMessage other = await SendAsync("GET", ETH0);
		using HttpResponseMessage meta = await SendAsync("GET", "/.well-known/host-meta");

		// Assert
		Assert.Equal(HttpStatusCode.OK, other.StatusCode);
		Assert.Equal(links, (await TextAsync(meta)).Split("<Link ").Length - 1);
	}
}
