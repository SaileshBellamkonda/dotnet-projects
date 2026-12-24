// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Sessions;
using GoldBull.Ssh.Resume.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Resume;

public sealed partial class ResumeTests
{
	[Fact]
	[Trait("Case", "TC-RESUME-036")]
	public async Task WindowChangeAndSignal_ReachTheProgramBeforeAndAfterAResume()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await TerminalAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);

		await session.ResizeAsync(new SshTerminalSize(100, 30), Token);
		await session.SignalAsync("INT", Token);
		Assert.Equal(new SshTerminalSize(100, 30), await program.Sizes.Reader.ReadAsync(Token));
		Assert.Equal("INT", await program.Signals.Reader.ReadAsync(Token));

		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);
		await session.ResumeAsync(Token);

		Assert.Equal(new SshTerminalSize(100, 30), await program.Sizes.Reader.ReadAsync(Token));
		await session.ResizeAsync(new SshTerminalSize(120, 40), Token);
		await session.SignalAsync("HUP", Token);
		Assert.Equal(new SshTerminalSize(120, 40), await program.Sizes.Reader.ReadAsync(Token));
		Assert.Equal("HUP", await program.Signals.Reader.ReadAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-RESUME-037")]
	public async Task WindowChangedWhileDisconnected_ReachesTheProgramAfterTheAttach()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await TerminalAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);

		await session.ResizeAsync(new SshTerminalSize(90, 20), Token);
		await session.ResizeAsync(new SshTerminalSize(132, 50), Token);

		Assert.False(session.Completion.IsCompleted);
		Assert.True(session.CanResume);
		await session.ResumeAsync(Token);
		await session.ResizeAsync(new SshTerminalSize(80, 25), Token);
		Assert.Equal(new SshTerminalSize(132, 50), await program.Sizes.Reader.ReadAsync(Token));
		Assert.Equal(new SshTerminalSize(80, 25), await program.Sizes.Reader.ReadAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-RESUME-038")]
	public async Task SignalWhileDisconnected_FailsAndIsNotDeliveredLater()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await TerminalAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await session.SignalAsync("INT", Token));
		await session.ResumeAsync(Token);
		await session.SignalAsync("HUP", Token);

		Assert.Equal("HUP", await program.Signals.Reader.ReadAsync(Token));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-RESUME-039")]
	public async Task ServerDisconnect_EndsTheSessionWithoutAResume(bool resumable)
	{
		ResumeServer server = await StartServerAsync();
		ISshResumableClient client = BuildClient().GetRequiredService<ISshResumableClient>();
		SshConnectionIdentity identity = resumable ? Identity() : Identity(new SshKeyboardInteractiveAuthenticationMethod(new NoAnswers()));
		await using ISshResumableSession session = await client.StartShellAsync(identity, cancellationToken: Token);
		await server.NextProgramAsync(Token);
		Assert.Equal(resumable, session.CanResume);

		Assert.True(await server.Connections.DisconnectAsync(Assert.Single(server.Connections.List()).ConnectionId, cancellationToken: Token));

		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Completion.WaitAsync(Token));
		Assert.True(ended.Disconnect?.SentByPeer);
		Assert.False(session.CanResume);
		await Assert.ThrowsAnyAsync<SshException>(async () => await session.ResizeAsync(new SshTerminalSize(90, 20), Token));
		await Assert.ThrowsAnyAsync<SshException>(async () => await session.SignalAsync("INT", Token));
		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));
		Assert.Equal(resumable ? SshResumeFailure.Refused : SshResumeFailure.NotAvailable, failure.Failure);

		if (resumable)
		{
			Assert.Equal(1, server.Authentications);
			await Assert.ThrowsAsync<SshDisconnectedException>(async () => await session.Stream.ReadExactlyAsync(new byte[1], Token));
		}
	}

	[Fact]
	[Trait("Case", "TC-RESUME-040")]
	public async Task DroppedConnection_GetsNoDisconnectMessageWhateverTheServerDoesAsItEnds()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings
		{
			Server = static builder => builder.ConfigureChannels(static channels => channels.AddChannelHandler(ResumeServer.OWNER, new DisconnectsAsItEnds())),
		});
		ISshConnection old = await ConnectRawAsync();
		await old.OpenChannelAsync(DisconnectsAsItEnds.TYPE, cancellationToken: Token);
		(ISshChannel _, byte[] secret) = await StartRawAsync(old);
		await server.NextProgramAsync(Token);

		await AttachRawAsync(await ConnectRawAsync(), secret);

		await old.Closed.WaitAsync(Token);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
			await old.OpenChannelAsync("session", cancellationToken: Token));
		Assert.False(ended.Disconnect?.SentByPeer);
	}

	private async Task<ISshResumableSession> TerminalAsync()
	{
		ISshResumableClient client = BuildClient().GetRequiredService<ISshResumableClient>();

		return await client.StartShellAsync(
			Identity(),
			new SshSessionRequest { Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24) } },
			Token);
	}

	// Stands for any part of a server that closes its connection when its work there is cancelled.
	private sealed class DisconnectsAsItEnds : ISshChannelHandler
	{
		public const string TYPE = "closing@example.invalid";

		public string ChannelType => TYPE;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);

			// Left registered: it has to run inside the end of the connection, not after the channel has closed.
			_ = cancellationToken.Register(() => _ = request.Connection.DisconnectAsync().AsTask());
			await channel.Closed;
		}
	}
}
