// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// Tests of the core of the server: the hello exchange (RFC 6241 section 8.1), the framing (RFC 6242 sections 4.1 to 4.3) and the handling of rpc messages (RFC 6241 sections 4 and 7.8, appendix A).
/// </summary>
public sealed class NetConfServerCoreTests
{
	private static XNamespace Base => NetConfServerTestClient.Base;

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Section 8.1: the server hello lists the configured capabilities and a session id of its own for each session.</summary>
	[Fact]
	public async Task Hello_ListsTheCapabilitiesAndASessionId()
	{
		NetConfLoopbackServer server = new(null, "base:1.1", "candidate:1.0");

		await using NetConfServerTestClient first = await NetConfServerTestClient.OpenAsync(server);
		await using NetConfServerTestClient second = await NetConfServerTestClient.OpenAsync(server);

		Assert.Equal(["capabilities", "session-id"], first.ServerHello.Elements().Select(static element => element.Name.LocalName));
		Assert.Equal(["urn:ietf:params:netconf:base:1.1", "urn:ietf:params:netconf:capability:candidate:1.0"], first.ServerHello.Descendants(Base + "capability").Select(static capability => capability.Value));
		Assert.NotEqual(first.SessionId, second.SessionId);
		Assert.Equal(2, server.ConnectionsOpened);
		Assert.Equal(0, server.RequestsSeen);
	}

	/// <summary>RFC 6242 section 4.1: chunked framing only when both peers offer base 1.1; the message-id is echoed with the other attributes (RFC 6241 section 4.2).</summary>
	/// <param name="serverVersion">The highest version of the server.</param>
	/// <param name="clientVersion">The highest version of the client.</param>
	/// <param name="chunked">Whether chunks are used.</param>
	[Theory]
	[InlineData("1.1", "1.1", true)]
	[InlineData("1.1", "1.0", false)]
	[InlineData("1.0", "1.1", false)]
	[InlineData("1.0", "1.0", false)]
	public async Task Rpc_IsAnsweredInTheNegotiatedFraming(string serverVersion, string clientVersion, bool chunked)
	{
		NetConfLoopbackServer server = new(null, "base:1.0", $"base:{serverVersion}");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server, "1.0", clientVersion);

		await client.SendAsync("<rpc message-id=\"a7\" extra=\"kept\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><get/></rpc>");
		XElement reply = XElement.Parse(await client.ReadAsync());

		Assert.Equal(chunked, client.Chunked);
		Assert.Equal("a7", reply.Attribute("message-id")!.Value);
		Assert.Equal("kept", reply.Attribute("extra")!.Value);
		Assert.StartsWith(chunked ? "\n#" : "<", server.Log[^1].Text, StringComparison.Ordinal);
		Assert.Equal(1, server.RequestsSeen);
		Assert.True(server.BytesReceived > 0);
	}

	/// <summary>RFC 6241 section 4.5: requests that are sent at once are processed one after the other and answered in order.</summary>
	[Fact]
	public async Task RequestsSentAtOnce_AreAnsweredInOrder()
	{
		NetConfLoopbackServer server = new(null, "base:1.1");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		for (int i = 0; i < 5; i++)
		{
			_ = await client.SendRpcAsync("<get/>");
		}

		for (int i = 1; i <= 5; i++)
		{
			Assert.Equal($"{i}", XElement.Parse(await client.ReadAsync()).Attribute("message-id")!.Value);
		}

		Assert.Equal(5, server.RequestsSeen);
	}

	/// <summary>Appendix A: an unknown operation.</summary>
	[Fact]
	public async Task AnUnknownOperation_IsNotSupported()
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(new(null, "base:1.1"));

		NetConfServerAsserts.Error(await client.RpcAsync("<frobnicate/>"), "operation-not-supported");
		NetConfServerAsserts.Error(await client.RpcAsync(string.Empty), "missing-element");
	}

	/// <summary>Section 4.1: an rpc without a message-id is a missing attribute; its reply has none to echo.</summary>
	[Fact]
	public async Task AnRpcWithoutAMessageId_IsAMissingAttribute()
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(new(null, "base:1.1"));

		await client.SendAsync("<rpc xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><get/></rpc>");
		XElement reply = XElement.Parse(await client.ReadAsync());

		NetConfServerAsserts.Error(reply, "missing-attribute");
		Assert.Null(reply.Attribute("message-id"));
		Assert.Equal("message-id", reply.Descendants(Base + "bad-attribute").Single().Value);
	}

	/// <summary>Appendix A: <c>malformed-message</c> exists in base 1.1 and is not sent to a 1.0 peer.</summary>
	/// <param name="version">The highest version of both peers.</param>
	/// <param name="tag">The expected tag.</param>
	[Theory]
	[InlineData("1.1", "malformed-message")]
	[InlineData("1.0", "bad-element")]
	public async Task AMalformedRpc_IsAnswered(string version, string tag)
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(new(null, "base:1.0", $"base:{version}"));

		await client.SendAsync("<rpc message-id=\"1\"><get></rpc>");

		NetConfServerAsserts.Error(XElement.Parse(await client.ReadAsync()), tag);
	}

	/// <summary>Section 7.8: <c>close-session</c> is answered and the stream is then closed.</summary>
	[Fact]
	public async Task CloseSession_AnswersAndCloses()
	{
		NetConfLoopbackServer server = new(null, "base:1.1");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		NetConfServerAsserts.Ok(await client.RpcAsync("<close-session/>"));

		Assert.True(await client.IsClosedAsync());
	}

	/// <summary>RFC 6242 section 4.2: broken chunk framing ends the session.</summary>
	[Fact]
	public async Task BrokenFraming_EndsTheSession()
	{
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(new(null, "base:1.1"));

		await client.SendRawAsync("\n#01\nx\n##\n");

		Assert.True(await client.IsClosedAsync());
	}

	/// <summary>A scripted reply replaces what the server would say about an operation.</summary>
	[Fact]
	public async Task SetReply_ReplacesTheContent()
	{
		NetConfLoopbackServer server = new(null, "base:1.1");
		server.SetReply("get", "<data xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><scripted xmlns=\"urn:example\"/></data>");
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		Assert.Equal("<scripted xmlns=\"urn:example\" />", NetConfServerAsserts.Data(await client.RpcAsync("<get/>")));
		Assert.Contains(server.Log, static entry => entry.FromClient && entry.Text.Contains("<get", StringComparison.Ordinal));
	}
}
