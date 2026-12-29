// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>
/// The opening of a session, and the first reads of one, against peers that are silent, slow, endless or wrong. Each ends within a bound with the documented failure, and the stream is disposed.
/// </summary>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session owns and disposes the scripted stream.")]
public sealed class NetConfSessionHostilePeerTests
{
	private const string BASE_10 = "urn:ietf:params:netconf:base:1.0";

	// The bound of every test: a hang fails here.
	private static readonly TimeSpan _bound = TimeSpan.FromSeconds(10);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static Task<NetConfSession> OpenAsync(NetConfHelloScript peer, TimeProvider? clock = null, TimeSpan? helloTimeout = null) =>
		NetConfSession.OpenAsync(peer, new() { HelloTimeout = helloTimeout ?? TimeSpan.FromSeconds(5), MaxMessageBytes = 4096 }, clock ?? TimeProvider.System, Token);

	private static async Task FailsAsync<TFailure>(Task task, NetConfHelloScript peer)
		where TFailure : Exception
	{
		_ = await Assert.ThrowsAsync<TFailure>(() => task.WaitAsync(_bound, Token));
		Assert.True(peer.IsDisposed);
	}

	/// <summary>A peer that says nothing: the hello timeout ends the open.</summary>
	[Fact]
	public async Task ASilentPeer_TimesOut()
	{
		ManualTimeProvider clock = new();
		NetConfHelloScript peer = new();

		Task<NetConfSession> open = OpenAsync(peer, clock);
		clock.Advance(TimeSpan.FromSeconds(6));

		await FailsAsync<DeviceConnectTimeoutException>(open, peer);
	}

	/// <summary>A peer that sends one byte a second: the timeout covers the whole hello, not each byte.</summary>
	[Fact]
	public async Task ASlowPeer_TimesOut()
	{
		ManualTimeProvider clock = new();
		NetConfHelloScript peer = new NetConfHelloScript { Tick = TimeSpan.FromSeconds(1), Clock = clock }.Sends(NetConfHelloScript.Hello());

		Task<NetConfSession> open = OpenAsync(peer, clock);
		await clock.AdvanceUntilCompletedAsync(open, TimeSpan.FromSeconds(1), maxSteps: 1000);

		await FailsAsync<DeviceConnectTimeoutException>(open, peer);
	}

	/// <summary>A hello that never ends stops at the message limit.</summary>
	[Fact]
	public async Task AnEndlessHello_IsCutOffAtTheLimit()
	{
		NetConfHelloScript peer = new NetConfHelloScript { Repeats = (byte)'a' }.Sends("<hello>");

		await FailsAsync<DeviceProtocolException>(OpenAsync(peer), peer);
	}

	/// <summary>A peer that never reads holds the write of the client; the timeout ends the open although the hello of the peer arrived.</summary>
	[Fact]
	public async Task APeerThatNeverReads_TimesOut()
	{
		ManualTimeProvider clock = new();
		NetConfHelloScript peer = new NetConfHelloScript { NeverReads = true }.Sends(NetConfHelloScript.Hello());

		Task<NetConfSession> open = OpenAsync(peer, clock);
		clock.Advance(TimeSpan.FromSeconds(6));

		await FailsAsync<DeviceConnectTimeoutException>(open, peer);
	}

	/// <summary>Bytes that are no framing, after the hello, break the session.</summary>
	/// <param name="highest">The highest base version of the server.</param>
	/// <param name="sent">What the peer sends after the hello.</param>
	[Theory]
	[InlineData("1.1", "garbage")]
	[InlineData("1.1", "<rpc-reply/>]]>]]>")]
	[InlineData("1.0", "<>\u0001]]>]]>\n#999999999\n")]
	public async Task HelloThenWrongBytes_BreaksTheSession(string highest, string sent)
	{
		NetConfHelloScript peer = new NetConfHelloScript { Closes = true }.Sends(NetConfHelloScript.Hello(capabilities: [BASE_10, $"urn:ietf:params:netconf:base:{highest}"]));
		await using NetConfSession session = await OpenAsync(peer).WaitAsync(_bound, Token);
		_ = peer.Sends(sent);

		if (highest == "1.1")
		{
			await FailsAsync<DeviceProtocolException>(session.ReceiveAsync(Token), peer);
			Assert.True(session.IsBroken);
		}
		else
		{
			// In end-of-message framing the bytes are a message; that it is no document is for the reader of replies to say. What follows it never ends and breaks the session.
			_ = await session.ReceiveAsync(Token).WaitAsync(_bound, Token);
			await FailsAsync<DeviceConnectionException>(session.ReceiveAsync(Token), peer);
			Assert.True(session.IsBroken);
		}
	}

	/// <summary>A peer that expects chunks to be used and sends them although only base 1.0 was agreed: nothing is delivered, and the end of the stream breaks the session.</summary>
	[Fact]
	public async Task ChunksWhereTheMarkerIsExpected_BreakTheSession()
	{
		NetConfHelloScript peer = new NetConfHelloScript { Closes = true }.Sends(NetConfHelloScript.Hello(capabilities: [BASE_10]));
		await using NetConfSession session = await OpenAsync(peer).WaitAsync(_bound, Token);
		_ = peer.Sends("\n#4\n<a/>\n##\n");

		await FailsAsync<DeviceConnectionException>(session.ReceiveAsync(Token), peer);
		Assert.True(session.IsBroken);
	}

	/// <summary>A peer that closes right after its hello: the first read finds the end.</summary>
	[Fact]
	public async Task ACloseAfterTheHello_BreaksTheSession()
	{
		NetConfHelloScript peer = new NetConfHelloScript { Closes = true }.Sends(NetConfHelloScript.Hello());
		await using NetConfSession session = await OpenAsync(peer).WaitAsync(_bound, Token);

		await FailsAsync<DeviceConnectionException>(session.ReceiveAsync(Token), peer);
		Assert.True(session.IsBroken);
	}

	/// <summary>Seeded mutations of a hello, silent or closing afterwards, open a session or fail as documented, and never keep a stream of a failure.</summary>
	[Fact]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A fixed seed makes a failure repeatable.")]
	public async Task MutatedHellos_EndAsDocumented()
	{
		Random random = new(8071);
		string valid = NetConfHelloScript.Hello();

		for (int round = 0; round < 500; round++)
		{
			char[] mutated = valid.ToCharArray();
			for (int changes = random.Next(1, 4); changes > 0; changes--)
			{
				mutated[random.Next(mutated.Length)] = (char)random.Next(1, 128);
			}

			NetConfHelloScript peer = new NetConfHelloScript { Closes = true }.Sends(new string(mutated));

			NetConfSession? session = null;
			Exception? failure = await Record.ExceptionAsync(async () => session = await OpenAsync(peer).WaitAsync(_bound, Token));

			Assert.True(failure is null or DeviceProtocolException or DeviceConnectionException or DeviceUnsupportedException, $"Round {round}: {failure?.GetType().Name}");
			Assert.Equal(failure is not null, peer.IsDisposed);
			if (session is not null)
			{
				await session.DisposeAsync();
			}
		}
	}
}
