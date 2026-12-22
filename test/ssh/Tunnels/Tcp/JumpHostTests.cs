// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Tunnels.Tcp.Doubles;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// Connections through jump hosts. Every server is a double, and only the first one can be reached without a jump.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class JumpHostTests : IDisposable
{
	private const string JUMP = "jump.example";
	private const string TARGET = "target.example";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public JumpHostTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-FWD-027")]
	public async Task OneJumpHost_SeesOnlyTheCiphertextOfTheInnerConnection()
	{
		await using PeerHost target = new(TARGET);
		await using PeerHost jump = new(JUMP);
		RelayHandler relay = new(_ => target.Connector);
		jump.ChannelHandlers.Add(relay);
		await using ForwardingClient client = new(new HostConnector(jump));
		Task<SshConnection> first = jump.AcceptAsync(Token);
		Task<SshConnection> second = target.AcceptAsync(Token);

		await using ISshConnection connection = await client.Client.ConnectThroughAsync(
			[ForwardingClient.Identity(JUMP)], ForwardingClient.Identity(TARGET), cancellationToken: Token);
		await first;
		await second;
		SshRequestReply reply = await connection.SendGlobalRequestAsync(new SshRequest("ping@goldbull.test", default, WantReply: true), Token);

		Assert.False(reply.Succeeded);
		string seen = Encoding.Latin1.GetString(relay.Seen);
		Assert.Contains("SSH-2.0-", seen, StringComparison.Ordinal);
		Assert.DoesNotContain(ForwardingClient.PASSWORD, seen, StringComparison.Ordinal);
		Assert.DoesNotContain("ping@goldbull.test", seen, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-FWD-028")]
	public async Task UnknownKeyOfTheTarget_FailsBeforeAnyCredentialIsSent()
	{
		await using PeerHost target = new(TARGET);
		await using PeerHost jump = new(JUMP);
		jump.ChannelHandlers.Add(new RelayHandler(_ => target.Connector));
		await using ForwardingClient client = new(new HostConnector(jump));
		_ = jump.AcceptAsync(Token);
		_ = target.AcceptAsync(Token);

		SshJumpException failed = await Assert.ThrowsAsync<SshJumpException>(() => client.Client.ConnectThroughAsync(
			[ForwardingClient.Identity(JUMP)],
			ForwardingClient.Identity(TARGET, decision: SshHostKeyDecision.Unknown),
			cancellationToken: Token).AsTask());

		Assert.Equal(2, failed.Hop);
		Assert.Equal(TARGET, failed.HostName);
		Assert.IsType<SshHostKeyException>(failed.InnerException, exactMatch: false);
		Assert.Empty(target.Passwords);
	}

	// A jump host that is offered nothing but direct-tcpip has had no session channel, so no agent was forwarded to it.
	[Fact]
	[Trait("Case", "TC-FWD-029")]
	public async Task EachServer_ReceivesItsOwnCredentialOnly()
	{
		await using PeerHost target = new(TARGET, "target-secret");
		await using PeerHost jump = new(JUMP, "jump-secret");
		ChannelRecorder sessions = new("session");
		jump.ChannelHandlers.Add(new RelayHandler(_ => target.Connector));
		jump.ChannelHandlers.Add(sessions);
		await using ForwardingClient client = new(new HostConnector(jump));
		Task<SshConnection> first = jump.AcceptAsync(Token);
		Task<SshConnection> second = target.AcceptAsync(Token);

		await using ISshConnection connection = await client.Client.ConnectThroughAsync(
			[ForwardingClient.Identity(JUMP, "jump-secret")],
			ForwardingClient.Identity(TARGET, "target-secret"),
			cancellationToken: Token);
		await first;
		await second;

		Assert.Equal("jump-secret", Assert.Single(jump.Passwords));
		Assert.Equal("target-secret", Assert.Single(target.Passwords));
		Assert.Equal(0, sessions.Count);
	}

	[Fact]
	[Trait("Case", "TC-FWD-030")]
	public async Task NineJumpHosts_AreRefusedBeforeAnyConnection()
	{
		HostConnector connector = new();
		await using ForwardingClient client = new(connector);
		SshConnectionIdentity[] route = [.. Enumerable.Range(1, 9).Select(static number => ForwardingClient.Identity($"jump{number}.example"))];

		await Assert.ThrowsAnyAsync<ArgumentException>(
			() => client.Client.ConnectThroughAsync(route, ForwardingClient.Identity(TARGET), cancellationToken: Token).AsTask());

		Assert.Empty(connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-FWD-031")]
	public async Task RefusalAtTheSecondHop_NamesItAndClosesTheFirst()
	{
		await using PeerHost third = new("jump3.example");
		await using PeerHost second = new("jump2.example", "not-the-password");
		await using PeerHost first = new("jump1.example");
		first.ChannelHandlers.Add(new RelayHandler(_ => second.Connector));
		second.ChannelHandlers.Add(new RelayHandler(_ => third.Connector));
		await using ForwardingClient client = new(new HostConnector(first));
		Task<SshConnection> opened = first.AcceptAsync(Token);
		_ = second.AcceptAsync(Token);

		SshJumpException failed = await Assert.ThrowsAsync<SshJumpException>(() => client.Client.ConnectThroughAsync(
			[ForwardingClient.Identity(first.HostName), ForwardingClient.Identity(second.HostName), ForwardingClient.Identity(third.HostName)],
			ForwardingClient.Identity(TARGET),
			cancellationToken: Token).AsTask());

		Assert.Equal(2, failed.Hop);
		Assert.Equal(second.HostName, failed.HostName);
		Assert.NotNull(failed.InnerException);
		SshConnection firstHop = await opened;
		await firstHop.Closed.WaitAsync(Token);
	}

	public void Dispose() => _timeout.Dispose();
}
