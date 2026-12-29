// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// Tests of the <c>hello</c> exchange (RFC 6241 section 8.1, RFC 6242 sections 3.1 and 4.1).
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns and disposes the scripted stream.")]
[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "Each test awaits its tasks before the source and the session are disposed.")]
public sealed class NetConfSessionHelloTests
{
	private const string CANARY = "canary-secret";

	private const string BASE_10 = "urn:ietf:params:netconf:base:1.0";

	private const string BASE_11 = "urn:ietf:params:netconf:base:1.1";

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static readonly Dictionary<string, (string Peer, Type Failure)> _refused = new(StringComparer.Ordinal)
	{
		["no session id"] = (NetConfHelloScript.Hello(string.Empty), typeof(DeviceProtocolException)),
		["session id zero"] = (NetConfHelloScript.Hello("<session-id>0</session-id>"), typeof(DeviceProtocolException)),
		["session id with a sign"] = (NetConfHelloScript.Hello("<session-id>+4</session-id>"), typeof(DeviceProtocolException)),
		["session id that is text"] = (NetConfHelloScript.Hello($"<session-id>{CANARY}</session-id>"), typeof(DeviceProtocolException)),
		["session id too large"] = (NetConfHelloScript.Hello("<session-id>4294967296</session-id>"), typeof(DeviceProtocolException)),
		["two session ids"] = (NetConfHelloScript.Hello("<session-id>4</session-id><session-id>5</session-id>"), typeof(DeviceProtocolException)),
		["no base capability"] = (NetConfHelloScript.Hello(capabilities: ["urn:example:" + CANARY]), typeof(DeviceProtocolException)),
		["unknown base version"] = (NetConfHelloScript.Hello(capabilities: ["urn:ietf:params:netconf:base:2.0"]), typeof(DeviceUnsupportedException)),
		["no capabilities"] = ("<hello xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\"/>]]>]]>", typeof(DeviceProtocolException)),
		["not well-formed"] = ($"<hello><{CANARY}]]>]]>", typeof(DeviceProtocolException)),
		["another document"] = ($"<rpc-reply xmlns=\"urn:ietf:params:xml:ns:netconf:base:1.0\">{CANARY}</rpc-reply>]]>]]>", typeof(DeviceProtocolException)),
		["another namespace"] = (NetConfHelloScript.Hello().Replace("xml:ns:netconf", "xml:ns:other", StringComparison.Ordinal), typeof(DeviceProtocolException)),
		["a second hello"] = (NetConfHelloScript.Hello() + NetConfHelloScript.Hello(), typeof(DeviceProtocolException)),
		["closed before the hello"] = ("<hello", typeof(DeviceConnectionException)),
		["closed at once"] = (string.Empty, typeof(DeviceConnectionException)),
	};

	public static TheoryData<string> Refused => [.. _refused.Keys];

	private static Task<NetConfSession> OpenAsync(Stream stream, NetConfOptions? options = null, TimeProvider? clock = null, CancellationToken? token = null) =>
		NetConfSession.OpenAsync(stream, options ?? new(), clock ?? TimeProvider.System, token ?? Token);

	/// <summary>Both peers send a hello; that of the client offers base 1.1 and 1.0, has no session id and ends with the marker.</summary>
	[Fact]
	public async Task Open_SendsTheHelloOfAClient()
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello());

		await using NetConfSession session = await OpenAsync(peer);

		string sent = Encoding.UTF8.GetString(peer.Written);
		Assert.EndsWith("</hello>]]>]]>", sent, StringComparison.Ordinal);
		Assert.Contains($"<capability>{BASE_11}</capability><capability>{BASE_10}</capability>", sent, StringComparison.Ordinal);
		Assert.DoesNotContain("session-id", sent, StringComparison.Ordinal);
	}

	/// <summary>Chunked framing applies after the hello when both sides offer base 1.1, else end-of-message framing stays.</summary>
	/// <param name="version">The highest base version of the server.</param>
	/// <param name="framing">The framing that follows.</param>
	/// <param name="start">How a message of the client starts then.</param>
	[Theory]
	[InlineData("1.1", 1, "\n#4\n")]
	[InlineData("1.0", 0, "<a/>]]>]]>")]
	public async Task Open_NegotiatesTheFraming(string version, int framing, string start)
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello(capabilities: [BASE_10, $"urn:ietf:params:netconf:base:{version}", "urn:ietf:params:netconf:capability:candidate:1.0"]));

		await using NetConfSession session = await OpenAsync(peer);
		int hello = peer.Written.Length;
		await session.SendAsync("<a/>"u8.ToArray(), Token);

		Assert.Equal((NetConfFraming)framing, session.Framing);
		Assert.StartsWith(start, Encoding.UTF8.GetString(peer.Written[hello..]), StringComparison.Ordinal);
		Assert.Equal(4u, session.SessionId);
		Assert.Equal(4u, session.Capabilities.SessionId);
		Assert.True(session.Capabilities.SupportsCandidate);
		Assert.False(session.IsBroken);
		Assert.False(peer.IsDisposed);
	}

	/// <summary>A message after the hello is read in the negotiated framing.</summary>
	[Fact]
	public async Task Receive_ReadsTheNegotiatedFraming()
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello());
		await using NetConfSession session = await OpenAsync(peer);
		_ = peer.Sends("\n#4\n<b/>\n##\n");

		Assert.Equal("<b/>"u8.ToArray(), await session.ReceiveAsync(Token));
	}

	/// <summary>A server sends nothing before a request, so anything that is already there with its hello is refused.</summary>
	[Fact]
	public async Task Open_RefusesDataBehindTheHello()
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello() + "\n#4\n<b/>\n##\n");

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => OpenAsync(peer));
	}

	/// <summary>Each refused hello fails with its kind, disposes the stream and repeats nothing of the peer.</summary>
	/// <param name="name">The case.</param>
	[Theory]
	[MemberData(nameof(Refused))]
	public async Task Open_RefusesABadHello(string name)
	{
		NetConfHelloScript peer = new NetConfHelloScript { Closes = true }.Sends(_refused[name].Peer);

		Exception failure = await Assert.ThrowsAsync(_refused[name].Failure, () => OpenAsync(peer));

		Assert.DoesNotContain(CANARY, failure.ToString(), StringComparison.Ordinal);
		Assert.True(peer.IsDisposed);
	}

	/// <summary>A hello over the size limit is a violation of the peer.</summary>
	[Fact]
	public async Task Open_RefusesAHelloOverTheLimit()
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello());

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => OpenAsync(peer, new() { MaxMessageBytes = 100 }));
		Assert.True(peer.IsDisposed);
	}

	/// <summary>Without a hello within <see cref="NetConfOptions.HelloTimeout"/> the connect timed out.</summary>
	[Fact]
	public async Task Open_WithoutAHello_TimesOut()
	{
		ManualTimeProvider clock = new();
		NetConfHelloScript peer = new();

		Task<NetConfSession> open = OpenAsync(peer, new() { HelloTimeout = TimeSpan.FromSeconds(3) }, clock);
		clock.Advance(TimeSpan.FromSeconds(2));
		Assert.False(open.IsCompleted);
		clock.Advance(TimeSpan.FromSeconds(2));

		_ = await Assert.ThrowsAsync<DeviceConnectTimeoutException>(() => open.WaitAsync(TimeSpan.FromSeconds(10), Token));
		Assert.True(peer.IsDisposed);
	}

	/// <summary>A cancellation of the caller is not a timeout.</summary>
	[Fact]
	public async Task Open_Cancelled_IsCancelled()
	{
		using CancellationTokenSource cancel = new();
		NetConfHelloScript peer = new();

		Task<NetConfSession> open = OpenAsync(peer, token: cancel.Token);
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => open.WaitAsync(TimeSpan.FromSeconds(10), Token));
		Assert.True(peer.IsDisposed);
	}

	/// <summary>A stream that ends between messages breaks the session.</summary>
	[Fact]
	public async Task Receive_AtTheEndOfTheStream_BreaksTheSession()
	{
		NetConfHelloScript peer = new NetConfHelloScript { Closes = true }.Sends(NetConfHelloScript.Hello());
		await using NetConfSession session = await OpenAsync(peer);

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => session.ReceiveAsync(Token));

		Assert.True(session.IsBroken);
		Assert.True(peer.IsDisposed);
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => session.SendAsync("<a/>"u8.ToArray(), Token));
	}

	/// <summary>A cancelled send or receive leaves the stream in an unknown state, so the session is broken.</summary>
	[Fact]
	public async Task ACancelledReceive_BreaksTheSession()
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello());
		await using NetConfSession session = await OpenAsync(peer);
		using CancellationTokenSource cancel = new();

		Task<byte[]> receive = session.ReceiveAsync(cancel.Token);
		await cancel.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => receive);
		Assert.True(session.IsBroken);
	}

	/// <summary>The session owns the stream.</summary>
	[Fact]
	public async Task Dispose_DisposesTheStream()
	{
		NetConfHelloScript peer = new NetConfHelloScript().Sends(NetConfHelloScript.Hello());
		NetConfSession session = await OpenAsync(peer);

		await session.DisposeAsync();
		await session.DisposeAsync();

		Assert.True(peer.IsDisposed);
	}
}
