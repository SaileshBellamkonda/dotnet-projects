// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Resume.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Resume;

public sealed partial class ResumeTests
{
	[Fact]
	[Trait("Case", "TC-RESUME-025")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The signer disposes its key.")]
	public async Task AnotherLoginOfTheSameUser_IsRefusedAndTheSessionStays()
	{
		ResumeServer server = await StartServerAsync();
		using SshEcdsaPrivateKey key = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		SshConnectionIdentity withKey = Identity(new SshPublicKeyAuthenticationMethod(key));
		byte[] ofPassword = await HoldAsync(server);
		server.KeyOptions = [new SshAuthorizedKeyOption("command-override", "report", IsCritical: true)];
		byte[] ofKey = await HoldAsync(server, await ConnectRawAsync(withKey));

		SshChannelOpenException otherMethod = await RefusedAsync(await ConnectRawAsync(withKey), ofPassword);
		await RefusedAsync(await ConnectRawAsync(Identity(new SshKeyboardInteractiveAuthenticationMethod(new NoAnswers()))), ofPassword);
		server.KeyOptions = [];
		SshChannelOpenException otherOptions = await RefusedAsync(await ConnectRawAsync(withKey), ofKey);

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, otherMethod.FailureReason);
		Assert.Equal((otherMethod.FailureReason, otherMethod.Description), (otherOptions.FailureReason, otherOptions.Description));
		await server.UntilHeldAsync(2, Token);
		await AttachRawAsync(await ConnectRawAsync(), ofPassword);
		server.KeyOptions = [new SshAuthorizedKeyOption("command-override", "report", IsCritical: true)];
		await AttachRawAsync(await ConnectRawAsync(withKey), ofKey);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-026")]
	public async Task SessionThatStillLooksConnected_IsTakenOver()
	{
		ResumeServer server = await StartServerAsync();
		ISshConnection old = await ConnectRawAsync();
		(ISshChannel _, byte[] secret) = await StartRawAsync(old);
		ResumeProgram program = await server.NextProgramAsync(Token);

		(ISshChannel channel, byte[] _) = await AttachRawAsync(await ConnectRawAsync(), secret);

		await old.Closed.WaitAsync(Token);
		SshDisconnectedException ended = await Assert.ThrowsAsync<SshDisconnectedException>(async () =>
			await old.OpenChannelAsync("session", cancellationToken: Token));
		Assert.Equal(SshDisconnectReason.ConnectionLost, ended.Disconnect?.Reason);
		Assert.False(ended.Disconnect?.SentByPeer);
		await program.WriteAsync("moved\n", Token);
		await ExpectAsync(channel.Stream, "moved\n");
		Assert.False(program.Disposed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-027")]
	public async Task LostAnswer_IsCoveredByTheNextAttempt()
	{
		ResumeServer server = await StartServerAsync();
		byte[] first = await HoldAsync(server);
		byte[] unanswered = RandomNumberGenerator.GetBytes(32);

		// The server acts on it; the client behaves as one that never learns of that.
		await OpenRawAsync(await ConnectRawAsync(), AttachData([first], unanswered));
		Network.CutLast();
		await server.UntilHeldAsync(1, Token);
		byte[] next = RandomNumberGenerator.GetBytes(32);
		await OpenRawAsync(await ConnectRawAsync(), AttachData([first, unanswered], next));
		Network.CutLast();
		await server.UntilHeldAsync(1, Token);

		await RefusedAsync(await ConnectRawAsync(), first);
		await RefusedAsync(await ConnectRawAsync(), unanswered);
		await AttachRawAsync(await ConnectRawAsync(), next);
	}

	[Theory]
	[InlineData((32 * 1024) - 1)]
	[InlineData((1024 * 1024) + 1)]
	[Trait("Case", "TC-RESUME-028")]
	public async Task ReplaySizeOutOfRange_IsRefused(int replaySize)
	{
		ResumeServer server = await StartServerAsync();
		ISshConnection connection = await ConnectRawAsync();

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await StartRawAsync(connection, replaySize));

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
		Assert.Empty(server.Programs);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-028")]
	public async Task SettingOutOfRange_StopsTheServerAtStart()
	{
		// The start wraps the failures of its checks where more than one finds the settings.
		Exception refused = await Assert.ThrowsAnyAsync<Exception>(() =>
			StartServerAsync(new ServerSettings { Options = static options => options.HeldSessionLifetime = TimeSpan.FromHours(25) }));

		Assert.Contains("A setting of session resume is out of range.", refused.Message, StringComparison.Ordinal);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-029")]
	public async Task SessionBeyondTheLimitOfTheServer_IsRefused()
	{
		await StartServerAsync(new ServerSettings { Options = static options => options.MaximumSessions = 2 });
		await StartRawAsync(await ConnectRawAsync());
		await StartRawAsync(await ConnectRawAsync("bob"));
		ISshConnection third = await ConnectRawAsync("carol");

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(async () => await StartRawAsync(third));

		Assert.Equal(SshChannelOpenFailureReason.ResourceShortage, refused.FailureReason);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-030")]
	public async Task ConnectionEndedByTheAdministrator_HoldsNothing()
	{
		ResumeServer server = await StartServerAsync();
		ISshConnection connection = await ConnectRawAsync();
		(ISshChannel _, byte[] secret) = await StartRawAsync(connection);
		ResumeProgram program = await server.NextProgramAsync(Token);
		string connectionId = Assert.Single(server.Connections.List()).ConnectionId;

		Assert.True(await server.Connections.DisconnectAsync(connectionId, cancellationToken: Token));

		await program.Disposed.WaitAsync(Token);
		await server.UntilHeldAsync(0, Token);
		await RefusedAsync(await ConnectRawAsync(), secret);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-031")]
	public async Task ProgramThatEndsWhileHeld_DeliversItsOutputAndStatus()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);
		await program.WriteAsync("done\n", Token);
		program.End(7);

		await session.ResumeAsync(Token);

		await ExpectAsync(session.Stream, "done\n");
		Assert.Equal(0, await session.Stream.ReadAsync(new byte[1], Token));
		Assert.Equal(7u, (await session.Completion.WaitAsync(Token)).ExitStatus);
		await program.Disposed.WaitAsync(Token);
		Assert.False(session.CanResume);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-032")]
	public async Task HeldForApproval_NeedsANewOneAtEveryAttach()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);
		server.Holds = static request => request.RequestName == "shell";
		ISshConnection connection = await ConnectRawAsync();

		SshChannelOpenException refused = await RefusedAsync(connection, secret);

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		await server.UntilHeldAsync(1, Token);
		server.Approves = true;
		await AttachRawAsync(connection, secret);
		Assert.Equal(2, server.Approvals);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-033")]
	public async Task EveryStep_IsWrittenToTheAuditTrail()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);
		SshAuditEvent held = Assert.Single(server.Events, static item => item.Type == SshAuditEventTypes.SESSION_HELD);

		await RefusedAsync(await ConnectRawAsync("bob"), secret);
		await AttachRawAsync(await ConnectRawAsync(), secret);
		// The attach is written after the channel is confirmed, so the client can be there first.
		while (!server.Events.Any(static item => item.Type == SshAuditEventTypes.SESSION_ATTACHED))
		{
			await Task.Delay(10, Token);
		}

		SshAuditEvent attached = Assert.Single(server.Events, static item => item.Type == SshAuditEventTypes.SESSION_ATTACHED);
		Network.CutLast();
		await server.UntilHeldAsync(1, Token);
		Time.Advance(TimeSpan.FromMinutes(6));
		await server.UntilHeldAsync(0, Token);

		Assert.Equal("alice", held.UserName);
		Assert.Equal(held.ConnectionId, attached.Properties["previousConnectionId"]);
		Assert.NotEqual(held.ConnectionId, attached.ConnectionId);
		Assert.Single(server.Events, static item => item.Type == SshAuditEventTypes.SESSION_ATTACH_REFUSED && item.UserName == "bob");

		while (!server.Events.Any(static item => item.Type == SshAuditEventTypes.SESSION_ENDED && item.Action == "lifetime"))
		{
			await Task.Delay(10, Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-RESUME-033")]
	public async Task AttachThatCannotBeWritten_IsDroppedAndTheSessionStays()
	{
		ResumeServer server = await StartServerAsync();
		byte[] secret = await HoldAsync(server);
		server.Fails = static item => item.Type == SshAuditEventTypes.SESSION_ATTACHED;
		ISshConnection connection = await ConnectRawAsync();

		byte[] next = RandomNumberGenerator.GetBytes(32);

		// The confirmation may arrive before the connection is dropped, or be lost with it.
		try
		{
			await OpenRawAsync(connection, AttachData([secret], next));
		}
		catch (SshException)
		{
			// Lost with it.
		}

		await connection.Closed.WaitAsync(Token);
		await server.UntilHeldAsync(1, Token);
		server.Fails = null;
		// As the client does, which was not told which of the two is current.
		await OpenRawAsync(await ConnectRawAsync(), AttachData([secret, next], RandomNumberGenerator.GetBytes(32)));
	}

	[Fact]
	[Trait("Case", "TC-RESUME-033")]
	public async Task HoldThatCannotBeWritten_EndsTheSession()
	{
		ResumeServer server = await StartServerAsync();
		await StartRawAsync(await ConnectRawAsync());
		ResumeProgram program = await server.NextProgramAsync(Token);
		server.Fails = static item => item.Type == SshAuditEventTypes.SESSION_HELD;

		Network.Cut();

		await program.Disposed.WaitAsync(Token);
		await server.UntilHeldAsync(0, Token);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-034")]
	public async Task LoginThatNamesNoCredential_IsNeverHeld()
	{
		ResumeServer server = await StartServerAsync();
		ISshResumableClient client = BuildClient().GetRequiredService<ISshResumableClient>();
		SshConnectionIdentity identity = Identity(new SshKeyboardInteractiveAuthenticationMethod(new NoAnswers()));
		await using ISshResumableSession session = await client.StartShellAsync(identity, cancellationToken: Token);
		ResumeProgram program = await server.NextProgramAsync(Token);
		await program.WriteAsync("plain\n", Token);
		await ExpectAsync(session.Stream, "plain\n");

		Assert.False(session.CanResume);
		await LoseAsync(session);

		await program.Disposed.WaitAsync(Token);
		await server.UntilHeldAsync(0, Token);
		await Assert.ThrowsAsync<SshDisconnectedException>(() => session.Completion);
		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));
		Assert.Equal(SshResumeFailure.NotAvailable, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-035")]
	public async Task AfterAnAttach_NothingStarts()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings
		{
			Server = static builder => builder.ConfigureChannels(static channels => channels.AddChannelRequestHandler(ResumeServer.OWNER, new Noting())),
		});
		ISshConnection first = await ConnectRawAsync();
		(ISshChannel started, byte[] secret) = await StartRawAsync(first);

		// The request of a consumer is served on the channel that started the session, and no longer after an attach.
		Assert.True(await started.SendRequestAsync(new SshRequest(Noting.NAME, default, WantReply: true), Token));
		Network.CutLast();
		await server.UntilHeldAsync(1, Token);
		(ISshChannel channel, byte[] _) = await AttachRawAsync(await ConnectRawAsync(), secret);

		Assert.False(await channel.SendRequestAsync(new SshRequest(Noting.NAME, default, WantReply: true), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Signal("INT"), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command("id"), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Subsystem("sftp"), Token));
		Assert.Single(server.Programs);
	}

	private sealed class Noting : ISshChannelRequestHandler
	{
		public const string NAME = "note@example.invalid";

		public string ChannelType => "session";

		public string RequestName => NAME;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);
	}

	private sealed class NoAnswers : ISshPromptHandler
	{
		public ValueTask<IReadOnlyList<char[]>?> AnswerAsync(SshPromptRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyList<char[]>?>([]);
	}
}
