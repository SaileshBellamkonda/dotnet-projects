// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <content>Damaged replies, agents that hang and requests that are refused or given up.</content>
public sealed partial class AgentClientTests
{
	/// <summary>Replies to a list request that no agent may send.</summary>
	public static TheoryData<byte[]> DamagedReplies =>
	[
		// A message of no bytes, so of no type.
		new byte[] { 0, 0, 0, 0 },
		new AgentMessage(AgentNumbers.SUCCESS, []).Frame,
		// One key whose blob names no type.
		new AgentMessage(AgentNumbers.IDENTITIES_ANSWER, new PeerDataWriter().WriteUInt32(1).WriteString(string.Empty).WriteString("comment").ToArray()).Frame,
		// Bytes after the last key.
		new AgentMessage(AgentNumbers.IDENTITIES_ANSWER, new PeerDataWriter().WriteUInt32(0).WriteUInt32(0).ToArray()).Frame,
		// A string that goes beyond the reply.
		new AgentMessage(AgentNumbers.IDENTITIES_ANSWER, new PeerDataWriter().WriteUInt32(1).WriteUInt32(100).WriteUInt32(0).ToArray()).Frame,
		// The connection ends inside the message, and inside the length field.
		new byte[] { 0, 0, 0, 100, AgentNumbers.IDENTITIES_ANSWER, 0, 0 },
		new byte[] { 0, 0 },
	];

	// A damaged reply leaves no way to tell where the next one begins, so the connection is given up (RFC 9987 section 5).
	[Theory]
	[Trait("Case", "TC-AGENT-049")]
	[MemberData(nameof(DamagedReplies))]
	public async Task Reply_ThatIsDamaged_ClosesTheConnection_AndTheNextRequestConnectsAgain(byte[] damaged)
	{
		using RawDuplex first = new(damaged);
		using RawDuplex second = new(FakeAgent.Identities(Blob(1)));
		RawAgent agent = new(index => index == 0 ? first : second);
		await using SshAgentClient client = new(agent);

		await AssertFailureAsync(SshKeyFailure.Malformed, () => client.GetIdentitiesAsync(Token).AsTask());
		await first.Disposed.WaitAsync(Token);

		Assert.Single(await client.GetIdentitiesAsync(Token));
		Assert.Equal(2, agent.Connections);
	}

	// A connection of the caller's own may fail while it is disposed; the next request is not held up by that.
	[Fact]
	[Trait("Case", "TC-AGENT-049")]
	public async Task Connection_ThatFailsToClose_DoesNotHoldUpTheNextRequest()
	{
		using RawDuplex first = new([0, 0, 0, 0]) { DisposeFailure = new InvalidOperationException("Planted.") };
		using RawDuplex second = new(FakeAgent.Identities(Blob(1)));
		await using SshAgentClient client = new(new RawAgent(index => index == 0 ? first : second));

		await Assert.ThrowsAnyAsync<Exception>(() => client.GetIdentitiesAsync(Token).AsTask());

		Assert.Single(await client.GetIdentitiesAsync(Token));
	}

	// A refusal is a whole reply, so the connection stays (RFC 9987 section 5.1).
	[Fact]
	[Trait("Case", "TC-AGENT-053")]
	public async Task Request_ThatIsRefused_KeepsTheConnection()
	{
		int lists = 0;
		FakeAgent agent = new(request => request.Type switch
		{
			AgentNumbers.REQUEST_IDENTITIES => ++lists == 1 ? FakeAgent.Failure() : FakeAgent.Identities(Blob(1)),
			_ => FakeAgent.Failure(),
		});
		await using SshAgentClient client = new(agent);

		await AssertFailureAsync(SshKeyFailure.Unspecified, () => client.GetIdentitiesAsync(Token).AsTask());
		SshAgentIdentity key = Assert.Single(await client.GetIdentitiesAsync(Token));
		await AssertFailureAsync(SshKeyFailure.Unspecified, () => key.SignAsync("ssh-ed25519", new byte[] { 1 }, Token).AsTask());

		Assert.Equal(1, agent.Connections);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Agent_ThatEndsWithoutAnswering_IsUnavailable()
	{
		using RawDuplex connection = new([]);
		await using SshAgentClient client = new(new RawAgent(_ => connection));

		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => client.GetIdentitiesAsync(Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Agent_ThatCannotBeReached_IsUnavailable()
	{
		await using SshAgentClient client = new(new RawAgent(_ => throw new IOException("Nothing listens.")));

		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => client.GetIdentitiesAsync(Token).AsTask());
	}

	// The limit covers connecting too, also against a connector that pays no attention to its token.
	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Connect_ThatNeverEnds_TimesOut_AndALateConnectionIsDisposed()
	{
		ManualTimeProvider time = new();
		PendingAgent agent = new();
		await using SshAgentClient client = new(agent, new SshAgentClientOptions { TimeProvider = time });

		Task<IReadOnlyList<SshAgentIdentity>> listing = client.GetIdentitiesAsync(Token).AsTask();
		await Waiting.UntilAsync(() => agent.Asked, Token);
		time.Advance(TimeSpan.FromSeconds(60));
		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => listing);

		using RawDuplex late = new([]);
		agent.Arrive(late);
		await late.Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Read_ThatIgnoresCancellation_StillTimesOut()
	{
		ManualTimeProvider time = new();
		using RawDuplex connection = new([], silent: true);
		RawAgent agent = new(_ => connection);
		await using SshAgentClient client = new(agent, new SshAgentClientOptions { TimeProvider = time });

		Task<IReadOnlyList<SshAgentIdentity>> listing = client.GetIdentitiesAsync(Token).AsTask();
		await Waiting.UntilAsync(() => agent.Connections == 1, Token);
		time.Advance(TimeSpan.FromSeconds(60));

		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => listing);
		await connection.Disposed.WaitAsync(Token);
	}

	// The reply to a request given up would be read as the reply to the next one, so the connection goes with it.
	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Request_ThatTheCallerCancels_ClosesTheConnection()
	{
		int lists = 0;
		FakeAgent agent = new(_ => ++lists == 1 ? null : FakeAgent.Identities(Blob(1)));
		await using SshAgentClient client = new(agent);
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);

		Task<IReadOnlyList<SshAgentIdentity>> listing = client.GetIdentitiesAsync(caller.Token).AsTask();
		await Waiting.UntilAsync(() => agent.Received.Count == 1, Token);
		await caller.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listing);
		await agent.Closed.WaitAsync(Token);
		Assert.Single(await client.GetIdentitiesAsync(Token));
		Assert.Equal(2, agent.Connections);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Dispose_EndsARequestThatWaits()
	{
		FakeAgent agent = new(static _ => null);
		SshAgentClient client = new(agent);

		Task<IReadOnlyList<SshAgentIdentity>> listing = client.GetIdentitiesAsync(Token).AsTask();
		Task<IReadOnlyList<SshAgentIdentity>> queued = client.GetIdentitiesAsync(Token).AsTask();
		await Waiting.UntilAsync(() => agent.Received.Count == 1, Token);
		await client.DisposeAsync();

		await Assert.ThrowsAsync<ObjectDisposedException>(() => listing);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => queued);
		await Assert.ThrowsAsync<ObjectDisposedException>(() => client.GetIdentitiesAsync(Token).AsTask());
		await agent.Closed.WaitAsync(Token);
		await client.DisposeAsync();
	}

	[Theory]
	[Trait("Case", "TC-AGENT-050")]
	[InlineData(0, 2048, 262144)]
	[InlineData(-1, 2048, 262144)]
	[InlineData(60, -1, 262144)]
	[InlineData(60, 2048, 0)]
	[InlineData(60, 2048, int.MaxValue)]
	public void Options_ThatBoundNothing_AreRefused(int seconds, int identities, int length)
	{
		SshAgentClientOptions options = new()
		{
			ReplyTimeout = TimeSpan.FromSeconds(seconds),
			MaximumIdentities = identities,
			MaximumMessageLength = length,
		};

		Assert.Throws<ArgumentOutOfRangeException>(() => new SshAgentClient(new FakeAgent(static _ => null), options));
	}

	// An RSA key is offered with SHA-2 only, and each name asks the agent for its own flag (RFC 9987 section 5.6.1).
	[Fact]
	[Trait("Case", "TC-AGENT-054")]
	public async Task RsaKey_IsUsedWithSha2Only()
	{
		List<uint> flags = [];
		FakeAgent agent = new(request =>
		{
			if (request.Type == AgentNumbers.REQUEST_IDENTITIES)
			{
				return FakeAgent.Identities(new PeerDataWriter().WriteString("ssh-rsa").WriteMpint(65537).WriteMpint(long.MaxValue).ToArray());
			}

			PeerDataReader reader = new(request.Contents);
			reader.ReadString();
			reader.ReadString();
			flags.Add(reader.ReadUInt32());

			return FakeAgent.Signature("rsa-sha2-256");
		});
		await using SshAgentClient client = new(agent);
		SshAgentIdentity key = Assert.Single(await client.GetIdentitiesAsync(Token));

		Assert.Equal(["rsa-sha2-512", "rsa-sha2-256"], key.Algorithms);
		await AssertFailureAsync(SshKeyFailure.AlgorithmNotSupported, () => key.SignAsync("ssh-rsa", new byte[] { 1 }, Token).AsTask());
		ReadOnlyMemory<byte> signature = await key.SignAsync("rsa-sha2-256", new byte[] { 1 }, Token);

		Assert.Equal([0x02U], flags);
		Assert.Equal("rsa-sha2-256", Encoding.ASCII.GetString(new PeerDataReader(signature.ToArray()).ReadString().Span));
	}

	/// <summary>A connector whose connection comes when the test says so, whatever its token says.</summary>
	private sealed class PendingAgent : ISshAgentConnector
	{
		private readonly TaskCompletionSource<ISshDuplex> _connection = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public bool Asked { get; private set; }

		public void Arrive(ISshDuplex connection) => _connection.SetResult(connection);

		public ValueTask<ISshDuplex> ConnectAsync(CancellationToken cancellationToken = default)
		{
			Asked = true;

			return new ValueTask<ISshDuplex>(_connection.Task);
		}
	}
}
