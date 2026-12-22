// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Agent.Doubles;

namespace GoldBull.Ssh.Agent;

/// <summary>The client of an agent against a scripted one (RFC 9987 sections 5.5 and 5.6).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class AgentClientTests : IDisposable
{
	private const int REPLY_LIMIT = 256 * 1024;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public AgentClientTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-AGENT-049")]
	public async Task List_WithACountLargerThanTheReply_IsMalformed()
	{
		FakeAgent agent = new(static _ => new AgentMessage(AgentNumbers.IDENTITIES_ANSWER, [0xFF, 0xFF, 0xFF, 0xFF]).Frame);
		await using SshAgentClient client = new(agent);

		await AssertFailureAsync(SshKeyFailure.Malformed, () => client.GetIdentitiesAsync(Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-AGENT-050")]
	public async Task List_AcceptsTheMostIdentities_AndNotOneMore()
	{
		int count = 2048;
		FakeAgent agent = new(_ => FakeAgent.Identities([.. Enumerable.Range(0, count).Select(Blob)]));
		await using SshAgentClient client = new(agent);

		Assert.Equal(2048, (await client.GetIdentitiesAsync(Token)).Count);
		count = 2049;

		await AssertFailureAsync(SshKeyFailure.LimitExceeded, () => client.GetIdentitiesAsync(Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-AGENT-051")]
	public async Task Signature_ThatIsNeverAnswered_TimesOut_AndTheConnectionIsClosed()
	{
		ManualTimeProvider time = new();
		FakeAgent agent = new(static request => request.Type == AgentNumbers.REQUEST_IDENTITIES ? FakeAgent.Identities(Blob(0)) : null);
		await using SshAgentClient client = new(agent, new SshAgentClientOptions { TimeProvider = time });
		SshAgentIdentity key = Assert.Single(await client.GetIdentitiesAsync(Token));

		Task<ReadOnlyMemory<byte>> signing = key.SignAsync("ssh-ed25519", new byte[] { 1 }, Token).AsTask();
		await Waiting.UntilAsync(() => agent.Received.Count == 2, Token);
		time.Advance(TimeSpan.FromSeconds(59));
		await Task.Delay(100, Token);
		Assert.False(signing.IsCompleted);
		time.Advance(TimeSpan.FromSeconds(1));

		await AssertFailureAsync(SshKeyFailure.DeviceUnavailable, () => signing);
		await agent.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-052")]
	public async Task Reply_LongerThanTheLimit_ClosesTheConnectionUnread()
	{
		// The length field alone: a client that waited for the body would never finish.
		byte[] length = new PeerDataWriter().WriteUInt32(REPLY_LIMIT + 1).ToArray();
		FakeAgent agent = new(_ => length);
		await using SshAgentClient client = new(agent);

		await AssertFailureAsync(SshKeyFailure.LimitExceeded, () => client.GetIdentitiesAsync(Token).AsTask());

		await agent.Closed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-053")]
	public async Task Authentication_WhenTheAgentRefusesAKey_GoesOnWithTheNext()
	{
		byte[] refused = Blob(1);
		byte[] used = Blob(2);
		FakeAgent agent = new(request => request.Type switch
		{
			AgentNumbers.REQUEST_IDENTITIES => FakeAgent.Identities(refused, used),
			_ => new PeerDataReader(request.Contents).ReadString().Span.SequenceEqual(refused)
				? FakeAgent.Failure()
				: FakeAgent.Signature("ssh-ed25519"),
		});
		await using SshAgentClient keys = new(agent);
		await using AgentPeerHost host = new();
		host.AcceptedKeys.Add(refused);
		host.AcceptedKeys.Add(used);
		await using AgentSshClient client = new(host.Connector, forwarding: false);

		(ISshConnection connection, _) = await host.ConnectAsync(client, Token, new SshPublicKeyAuthenticationMethod(await keys.GetIdentitiesAsync(Token)));

		Assert.False(connection.Closed.IsCompleted);
		Assert.Equal(used, Assert.Single(host.SignedWith));
	}

	[Fact]
	[Trait("Case", "TC-AGENT-054")]
	public async Task Signature_UnderAnotherName_IsRefused()
	{
		uint flags = 0;
		FakeAgent agent = new(request =>
		{
			if (request.Type == AgentNumbers.REQUEST_IDENTITIES)
			{
				return FakeAgent.Identities(new PeerDataWriter().WriteString("ssh-rsa").WriteMpint(65537).WriteMpint(long.MaxValue).ToArray());
			}

			PeerDataReader reader = new(request.Contents);
			reader.ReadString();
			reader.ReadString();
			flags = reader.ReadUInt32();

			return FakeAgent.Signature("ssh-rsa");
		});
		await using SshAgentClient client = new(agent);
		SshAgentIdentity key = Assert.Single(await client.GetIdentitiesAsync(Token));

		await AssertFailureAsync(SshKeyFailure.Malformed, () => key.SignAsync("rsa-sha2-512", new byte[] { 1 }, Token).AsTask());

		Assert.Equal(0x04U, flags);
	}

	[Fact]
	[Trait("Case", "TC-AGENT-055")]
	public async Task Authentication_ThroughTheAgent_AsksForTheListAndSignaturesOnly()
	{
		byte[] key = Blob(1);
		FakeAgent agent = new(request => request.Type == AgentNumbers.REQUEST_IDENTITIES ? FakeAgent.Identities(key) : FakeAgent.Signature("ssh-ed25519"));
		await using SshAgentClient keys = new(agent);
		await using AgentPeerHost host = new();
		host.AcceptedKeys.Add(key);
		await using AgentSshClient client = new(host.Connector, forwarding: false);

		await host.ConnectAsync(client, Token, new SshPublicKeyAuthenticationMethod(await keys.GetIdentitiesAsync(Token)));

		Assert.Equal([AgentNumbers.REQUEST_IDENTITIES, AgentNumbers.SIGN_REQUEST], agent.Received.Select(static request => request.Type));
	}

	/// <summary>Makes a public key blob of the Ed25519 form, which a client can list without knowing the key.</summary>
	private static byte[] Blob(int number)
	{
		byte[] key = new byte[32];
		BitConverter.TryWriteBytes(key, number);

		return new PeerDataWriter().WriteString("ssh-ed25519").WriteString(key).ToArray();
	}

	private static async Task AssertFailureAsync(SshKeyFailure expected, Func<Task> action)
	{
		SshKeyException failure = await Assert.ThrowsAsync<SshKeyException>(action);

		Assert.Equal(expected, failure.Failure);
	}
}
