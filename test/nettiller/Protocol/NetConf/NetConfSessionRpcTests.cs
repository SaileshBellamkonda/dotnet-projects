// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml;

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the rpc layer of a session: correlation (RFC 6241 section 4), serial processing (section 4.5), the deadline and the limit of a reply.
/// </summary>
public sealed class NetConfSessionRpcTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static void Get(XmlWriter writer)
	{
		writer.WriteStartElement("get", NetConfNamespaces.BASE);
		writer.WriteEndElement();
	}

	private static async Task<NetConfSession> OpenAsync(NetConfLoopbackConnector connector, NetConfOptions? options = null, TimeProvider? time = null) =>
		await NetConfSession.OpenAsync(await connector.ConnectAsync(null!, Token), options ?? new(), time ?? TimeProvider.System, Token);

	/// <summary>Each request has an id of its own, and the reply is the one that echoes it, in both framings.</summary>
	/// <param name="version">The highest base version of the server.</param>
	[Theory]
	[InlineData("base:1.1")]
	[InlineData("base:1.0")]
	public async Task SendRpcAsync_CorrelatesByMessageId(string version)
	{
		await using NetConfLoopbackConnector connector = new("base:1.0", version);
		await using NetConfSession session = await OpenAsync(connector);

		NetConfReply first = await session.SendRpcAsync(Get, cancellationToken: Token);
		NetConfReply second = await session.SendRpcAsync(Get, cancellationToken: Token);

		Assert.Equal(["1", "2"], [first.MessageId, second.MessageId]);
		Assert.NotNull(second.Data);
		Assert.False(session.IsBroken);
	}

	/// <summary>Ten concurrent callers: one request is outstanding at a time, and each gets its own reply.</summary>
	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns the stream.")]
	public async Task SendRpcAsync_KeepsOneRequestOutstanding()
	{
		await using NetConfLoopbackConnector connector = new();
		NetConfGatedStream gated = new(await connector.ConnectAsync(null!, Token));
		await using NetConfSession session = await NetConfSession.OpenAsync(gated, new(), TimeProvider.System, Token);
		gated.Hold();

		Task<NetConfReply>[] calls = [.. Enumerable.Range(0, 10).Select(_ => session.SendRpcAsync(Get, cancellationToken: Token))];
		while (connector.Server.RequestsSeen == 0)
		{
			await Task.Yield();
		}

		Assert.Equal(1, connector.Server.RequestsSeen);
		gated.Release();
		NetConfReply[] replies = await Task.WhenAll(calls);

		Assert.Equal(10, replies.Select(static reply => reply.MessageId).Distinct(StringComparer.Ordinal).Count());
		Assert.Equal(10, connector.Server.RequestsSeen);
	}

	/// <summary>A reply that cannot be the reply to the request is a protocol error, and the session is used no more.</summary>
	/// <param name="reply">What the peer answers; <c>{0}</c> is the id of the request.</param>
	[Theory]
	[InlineData("<rpc-reply message-id=\"99\" xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><ok/></rpc-reply>")]
	[InlineData("<rpc-reply xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"><ok/></rpc-reply>")]
	[InlineData("<notification xmlns=\"urn:ietf:params:xml:ns:netconf:notification:1.0\"/>")]
	[InlineData("<rpc-reply message-id=\"{0}\" xmlns=\"urn:example\"><ok/></rpc-reply>")]
	[InlineData("this is no XML")]
	public async Task AReplyThatDoesNotFit_IsAProtocolError(string reply)
	{
		(NetConfScriptedPeer peer, NetConfSession session) = await NetConfScriptedPeer.OpenAsync(id => reply.Replace("{0}", id, StringComparison.Ordinal));
		await using NetConfScriptedPeer peerScope = peer;
		await using NetConfSession sessionScope = session;

		DeviceProtocolException failure = await Assert.ThrowsAsync<DeviceProtocolException>(() => session.SendRpcAsync(Get, cancellationToken: Token));

		Assert.DoesNotContain("99", failure.Message, StringComparison.Ordinal);
		Assert.True(session.IsBroken);
	}

	/// <summary>A second reply to a request, and a reply nobody asked for, are found at the next request or at this one.</summary>
	/// <param name="fault">The fault of the server.</param>
	/// <param name="succeeds">How many requests succeed before the protocol error.</param>
	[Theory]
	[InlineData((int)NetConfServerFault.DuplicateReply, 1)]
	[InlineData((int)NetConfServerFault.UnsolicitedReply, 0)]
	public async Task AnExtraReply_IsAProtocolError(int fault, int succeeds)
	{
		await using NetConfLoopbackConnector connector = new();
		connector.Server.Inject((NetConfServerFault)fault);
		await using NetConfSession session = await OpenAsync(connector);

		for (int i = 0; i < succeeds; i++)
		{
			_ = await session.SendRpcAsync(Get, cancellationToken: Token);
		}

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => session.SendRpcAsync(Get, cancellationToken: Token));
		Assert.True(session.IsBroken);
	}

	/// <summary>No reply in time: a read timeout, a broken session, and for a change an unknown state. The request is not sent again.</summary>
	/// <param name="changes">Whether the request changes the device.</param>
	/// <param name="impact">The expected impact.</param>
	[Theory]
	[InlineData(false, DeviceStateImpact.None)]
	[InlineData(true, DeviceStateImpact.Unknown)]
	public async Task ARequestWithoutAReply_TimesOut(bool changes, DeviceStateImpact impact)
	{
		ManualTimeProvider time = new();
		await using NetConfLoopbackConnector connector = new();
		connector.Server.Inject(NetConfServerFault.NoReply);
		await using NetConfSession session = await OpenAsync(connector, time: time);

		Task<NetConfReply> call = session.SendRpcAsync(Get, changes, Token);

		// The time passes only once the server has read the request, so that the timeout cannot overtake it.
		while (connector.Server.RequestsSeen == 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(10), Token);
		}

		await time.AdvanceUntilCompletedAsync(call, TimeSpan.FromSeconds(10), maxSteps: 10);
		DeviceReadTimeoutException failure = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => call);

		Assert.Equal(impact, failure.DeviceStateImpact);
		Assert.True(session.IsBroken);
		Assert.Equal(1, connector.Server.RequestsSeen);
	}

	/// <summary>Cancellation leaves a reply on the way, so the session is not used again.</summary>
	[Fact]
	public async Task Cancellation_BreaksTheSession()
	{
		await using NetConfLoopbackConnector connector = new();
		connector.Server.Inject(NetConfServerFault.NoReply);
		await using NetConfSession session = await OpenAsync(connector);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task<NetConfReply> call = session.SendRpcAsync(Get, cancellationToken: cancel.Token);
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
		Assert.True(session.IsBroken || connector.Server.RequestsSeen == 0);
	}

	/// <summary>A reply over the limit fails and breaks the session, whose stream still holds the rest.</summary>
	[Fact]
	public async Task AReplyOverTheLimit_Fails()
	{
		await using NetConfLoopbackConnector connector = new();
		connector.Server.OversizedReplyBytes = 100_000;
		connector.Server.Inject(NetConfServerFault.OversizedReply);
		await using NetConfSession session = await OpenAsync(connector, new() { MaxMessageBytes = 65536 });

		_ = await Assert.ThrowsAsync<DeviceOutputLimitExceededException>(() => session.SendRpcAsync(Get, cancellationToken: Token));

		Assert.True(session.IsBroken);
	}
}
