// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Xml.Linq;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// Proves that each fault of the server does what it says, as the log or the wire shows, so that a client test that passes on a fault does not pass on nothing.
/// </summary>
public sealed class NetConfServerFaultTests
{
	private static XNamespace Base => NetConfServerTestClient.Base;

	private static NetConfLoopbackServer Server(NetConfServerFault? fault = null, string version = "1.1")
	{
		NetConfLoopbackServer server = new(null, "base:1.0", $"base:{version}");
		if (fault is { } injected)
		{
			server.Inject(injected);
		}

		return server;
	}

	private static string[] Sent(NetConfLoopbackServer server) => [.. server.Log.Where(static entry => !entry.FromClient).Skip(1).Select(static entry => entry.Text)];

	private static async Task<string> ReadToEndAsync(NetConfServerTestClient client)
	{
		StringBuilder text = new();
		byte[] buffer = new byte[65536];
		int read;
		while ((read = await client.ReadRawAsync(buffer)) > 0)
		{
			_ = text.Append(Encoding.UTF8.GetString(buffer, 0, read));
		}

		return text.ToString();
	}

	/// <summary>A hello without base 1.1 or without a session id.</summary>
	[Fact]
	public async Task HelloFaults()
	{
		await using NetConfServerTestClient old = await NetConfServerTestClient.OpenAsync(Server(NetConfServerFault.HelloWithoutBase11));
		await using NetConfServerTestClient anonymous = await NetConfServerTestClient.OpenAsync(Server(NetConfServerFault.HelloWithoutSessionId));

		Assert.DoesNotContain(old.ServerHello.Descendants(Base + "capability"), static capability => capability.Value.EndsWith("base:1.1", StringComparison.Ordinal));
		Assert.Null(anonymous.ServerHello.Element(Base + "session-id"));
	}

	/// <summary>The reply in the framing that was not agreed.</summary>
	/// <param name="version">The version of the server.</param>
	/// <param name="start">How the wrong reply starts.</param>
	[Theory]
	[InlineData("1.1", "<rpc-reply")]
	[InlineData("1.0", "\n#")]
	public async Task WrongFraming(string version, string start)
	{
		NetConfLoopbackServer server = Server(NetConfServerFault.WrongFraming, version);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		_ = await client.SendRpcAsync("<get/>");
		byte[] buffer = new byte[4096];
		string received = Encoding.UTF8.GetString(buffer, 0, await client.ReadRawAsync(buffer));

		Assert.StartsWith(start, received, StringComparison.Ordinal);
		Assert.Equal(received, Assert.Single(Sent(server)));
	}

	/// <summary>The session closes after a part of the reply.</summary>
	[Fact]
	public async Task CloseMidReply()
	{
		NetConfLoopbackServer server = Server(NetConfServerFault.CloseMidReply);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		_ = await client.SendRpcAsync("<get/>");
		string received = await ReadToEndAsync(client);

		Assert.NotEmpty(received);
		Assert.DoesNotContain("\n##\n", received, StringComparison.Ordinal);
	}

	/// <summary>A reply larger than a limit.</summary>
	[Fact]
	public async Task OversizedReply()
	{
		NetConfLoopbackServer server = Server(NetConfServerFault.OversizedReply);
		server.OversizedReplyBytes = 100_000;
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		XElement reply = await client.RpcAsync("<get/>");

		Assert.True(reply.Value.Length >= 100_000);
		Assert.True(Assert.Single(Sent(server)).Length > 100_000);
	}

	/// <summary>A wrong or a missing message-id, and the id of another session.</summary>
	/// <param name="fault">The fault.</param>
	/// <param name="expected">The id of the reply, or empty for none.</param>
	[Theory]
	[InlineData((int)NetConfServerFault.WrongMessageId, "wrong-1")]
	[InlineData((int)NetConfServerFault.MissingMessageId, "")]
	[InlineData((int)NetConfServerFault.AnotherSessionReply, "other-7")]
	public async Task MessageIdFaults(int fault, string expected)
	{
		NetConfLoopbackServer server = Server();
		await using NetConfServerTestClient other = await NetConfServerTestClient.OpenAsync(server);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);
		await other.SendAsync("<rpc message-id=\"other-7\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><get/></rpc>");
		_ = await other.ReadAsync();
		server.Inject((NetConfServerFault)fault);

		XElement reply = await client.RpcAsync("<get/>");

		Assert.Equal(expected, reply.Attribute("message-id")?.Value ?? string.Empty);
	}

	/// <summary>Two replies to one request, and a reply nobody asked for.</summary>
	/// <param name="fault">The fault.</param>
	/// <param name="first">The id of the first reply.</param>
	[Theory]
	[InlineData((int)NetConfServerFault.DuplicateReply, "1")]
	[InlineData((int)NetConfServerFault.UnsolicitedReply, "unsolicited")]
	public async Task ExtraReplies(int fault, string first)
	{
		NetConfLoopbackServer server = Server((NetConfServerFault)fault);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		XElement one = await client.RpcAsync("<get/>");
		XElement two = XElement.Parse(await client.ReadAsync());

		Assert.Equal([first, "1"], [one.Attribute("message-id")!.Value, two.Attribute("message-id")!.Value]);
		Assert.Equal(2, Sent(server).Length);
	}

	/// <summary>One error of every tag of appendix A in one reply, or a warning alone.</summary>
	[Fact]
	public async Task ErrorFaults()
	{
		NetConfLoopbackServer server = Server(NetConfServerFault.EveryErrorTag);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		string[] tags = NetConfServerAsserts.Tags(await client.RpcAsync("<get/>"));
		server.Inject(NetConfServerFault.WarningOnly);
		XElement warned = await client.RpcAsync("<get/>");

		Assert.Equal(
			["in-use", "invalid-value", "too-big", "missing-attribute", "bad-attribute", "unknown-attribute", "missing-element", "bad-element", "unknown-element", "unknown-namespace", "access-denied",
				"lock-denied", "resource-denied", "rollback-failed", "data-exists", "data-missing", "operation-not-supported", "operation-failed", "partial-operation", "malformed-message"],
			tags);
		Assert.Equal("warning", Assert.Single(warned.Elements()).Element(Base + "error-severity")!.Value);
	}

	/// <summary>A request that is never answered is in the log, and nothing follows it.</summary>
	[Fact]
	public async Task NoReply()
	{
		NetConfLoopbackServer server = Server(NetConfServerFault.NoReply);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		_ = await client.SendRpcAsync("<get/>");
		XElement next = await client.RpcAsync("<get/>");

		Assert.Equal("2", next.Attribute("message-id")!.Value);
		Assert.Equal(2, server.RequestsSeen);
		_ = Assert.Single(Sent(server));
	}

	/// <summary>A reply that arrives one byte at a time.</summary>
	[Fact]
	public async Task ByteByByte()
	{
		NetConfLoopbackServer server = Server(NetConfServerFault.ByteByByte);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		_ = await client.SendRpcAsync("<get/>");

		Assert.Equal(1, await client.ReadRawAsync(new byte[4096]));
	}

	/// <summary>The faults of the channel apply to the messages of the server, one write each: the second message, the first reply, is dropped.</summary>
	[Fact]
	public async Task ChannelFaults()
	{
		NetConfLoopbackServer server = Server();
		server.ChannelFaults = ChannelFaultPlan.Empty.DropMessage(2);
		await using NetConfServerTestClient client = await NetConfServerTestClient.OpenAsync(server);

		_ = await client.SendRpcAsync("<get/>");
		XElement next = await client.RpcAsync("<get/>");

		Assert.Equal("2", next.Attribute("message-id")!.Value);
	}
}
