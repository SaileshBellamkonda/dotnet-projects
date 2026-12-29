// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

using GoldBull.Ssh.Resume.Doubles;
using GoldBull.Ssh.Server.Hosting;

namespace GoldBull.Ssh.Resume;

public sealed partial class ResumeTests
{
	[Theory]
	[InlineData(0)]
	[InlineData(1)]
	[InlineData(2)]
	[InlineData(3)]
	[InlineData(4)]
	[InlineData(5)]
	[InlineData(6)]
	[InlineData(7)]
	[InlineData(8)]
	[InlineData(9)]
	[Trait("Case", "TC-RESUME-014")]
	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "A seed gives the same cut points at every run.")]
	public async Task CutsAtRandomPoints_LoseAndRepeatNothing(int seed)
	{
		const int SIZE = 8 * 1024 * 1024;
		Allow(TimeSpan.FromMinutes(5));
		Random random = new(seed);
		byte[] toClient = new byte[SIZE];
		byte[] toServer = new byte[SIZE];
		random.NextBytes(toClient);
		random.NextBytes(toServer);
		int[] cuts = [.. Enumerable.Range(0, 10).Select(_ => random.Next(SIZE)).Order()];
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		byte[] atServer = new byte[SIZE];
		byte[] atClient = new byte[SIZE];

		Task serverReads = program.Stream.ReadExactlyAsync(atServer, Token).AsTask();
		Task serverWrites = program.Stream.WriteAsync(toClient, Token).AsTask();
		Task clientWrites = session.Stream.WriteAsync(toServer, Token).AsTask();
		int received = 0;

		foreach (int cut in cuts.Append(SIZE))
		{
			await session.Stream.ReadExactlyAsync(atClient.AsMemory(received, cut - received), Token);
			received = cut;

			if (cut < SIZE)
			{
				await LoseAsync(session);
				await server.UntilHeldAsync(1, Token);
				await session.ResumeAsync(Token);
			}
		}

		await Task.WhenAll(serverReads, serverWrites, clientWrites).WaitAsync(Token);
		Assert.True(toClient.AsSpan().SequenceEqual(atClient), "The client received other bytes than were sent.");
		Assert.True(toServer.AsSpan().SequenceEqual(atServer), "The server received other bytes than were sent.");
	}

	[Fact]
	[Trait("Case", "TC-RESUME-015")]
	public async Task DataBeyondTheReplayBuffer_FailsTheResumeAndEndsTheSession()
	{
		ResumeServer server = await StartServerAsync();
		ISshConnection connection = await ConnectRawAsync();
		(ISshChannel channel, byte[] secret) = await StartRawAsync(connection);
		ResumeProgram program = await server.NextProgramAsync(Token);
		byte[] data = new byte[(1024 * 1024) + 1];
		Task writing = program.Stream.WriteAsync(data, Token).AsTask();
		await channel.Stream.ReadExactlyAsync(new byte[data.Length], Token);
		await writing;
		Network.Cut();
		await server.UntilHeldAsync(1, Token);

		SshChannelOpenException lost = await RefusedAsync(await ConnectRawAsync(), secret);

		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, lost.FailureReason);
		await program.Disposed.WaitAsync(Token);
	}

	[Theory]
	[InlineData(11UL, 10)]
	[InlineData(0UL, 1536 * 1024)]
	[Trait("Case", "TC-RESUME-016")]
	public async Task OffsetThatCannotBeServed_FailsTheResume(ulong claimed, int sent)
	{
		ResumeServer server = await StartServerAsync();
		ISshConnection connection = await ConnectRawAsync();
		(ISshChannel channel, byte[] secret) = await StartRawAsync(connection);
		ResumeProgram program = await server.NextProgramAsync(Token);
		Task writing = program.Stream.WriteAsync(new byte[sent], Token).AsTask();
		await channel.Stream.ReadExactlyAsync(new byte[sent], Token);
		await writing;
		Network.Cut();
		await server.UntilHeldAsync(1, Token);

		SshChannelOpenException lost = await RefusedAsync(await ConnectRawAsync(), secret, claimed);

		Assert.Equal(SshChannelOpenFailureReason.ConnectFailed, lost.FailureReason);
		await program.Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-017")]
	public async Task Forwarding_EndsWithTheConnectionAndTheShellGoesOn()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		ISshConnection connection = session.Connection;
		using TcpListener echo = new(IPAddress.Loopback, 0);
		echo.Start();
		ISshChannel direct = await connection.OpenChannelAsync(
			"direct-tcpip",
			new SshChannelOptions
			{
				Data = new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32((uint)((IPEndPoint)echo.LocalEndpoint).Port).WriteString("127.0.0.1").WriteUInt32(40000).ToArray(),
			},
			Token);
		SshRequestReply listening = await connection.SendGlobalRequestAsync(
			new SshRequest("tcpip-forward", new PeerDataWriter().WriteString("127.0.0.1").WriteUInt32(0).ToArray(), WantReply: true),
			Token);
		int port = (int)new PeerDataReader(listening.Data).ReadUInt32();
		Assert.True(await ConnectsAsync(port));
		int reported = server.Events.Count(static item => item.Type == SshAuditEventTypes.FORWARDING);

		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);
		await session.ResumeAsync(Token);

		await direct.Closed.WaitAsync(Token);
		Assert.False(await ConnectsAsync(port));
		Assert.True(server.Events.Count(static item => item.Type == SshAuditEventTypes.FORWARDING) > reported);
		await program.WriteAsync("still\n", Token);
		await ExpectAsync(session.Stream, "still\n");
	}

	[Fact]
	[Trait("Case", "TC-RESUME-018")]
	public async Task ServerWithoutTheFeatureAfterALoss_IsReportedAndNothingStarts()
	{
		ResumeServer first = await StartServerAsync();
		ResumeServer restarted = await StartServerAsync(new ServerSettings { Resume = false });
		await using ISshResumableSession session = await ShellAsync();
		await first.NextProgramAsync(Token);
		await LoseAsync(session);
		Network.Server = restarted;

		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));

		Assert.Equal(SshResumeFailure.NotAvailable, failure.Failure);
		Assert.Empty(restarted.Programs);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-019")]
	public async Task HeldSession_ExpiresAfterFiveMinutes()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession early = await ShellAsync();
		await server.NextProgramAsync(Token);
		await using ISshResumableSession late = await ShellAsync();
		ResumeProgram expiring = await server.NextProgramAsync(Token);
		await LoseAsync(early);
		await late.Connection.Closed.WaitAsync(Token);
		await server.UntilHeldAsync(2, Token);

		Time.Advance(TimeSpan.FromMinutes(4));
		await early.ResumeAsync(Token);
		Time.Advance(TimeSpan.FromMinutes(2));
		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await late.ResumeAsync(Token));

		Assert.Equal(SshResumeFailure.Refused, failure.Failure);
		await expiring.Disposed.WaitAsync(Token);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-020")]
	public async Task HeldSession_CountsAgainstTheLimitOfTheUser()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings { Options = static options => options.MaximumSessionsPerUser = 2 });
		await using ISshResumableSession active = await ShellAsync();
		await using ISshResumableSession lost = await ShellAsync();
		Network.Cut(1);
		await server.UntilHeldAsync(1, Token);

		await Assert.ThrowsAsync<SshChannelOpenException>(ShellAsync);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-021")]
	public async Task Administrator_SeesAHeldSessionAndEndsIt()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);
		SshServerConnectionInfo held = Assert.Single(server.Connections.List(), static entry => entry.Held);

		Assert.Equal("alice", held.User?.UserName);
		Assert.True(await server.Connections.DisconnectAsync(held.ConnectionId, cancellationToken: Token));

		await program.Disposed.WaitAsync(Token);
		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));
		Assert.Equal(SshResumeFailure.Refused, failure.Failure);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-022")]
	public async Task PolicyThatNowDeniesTheShell_RefusesAndEndsTheSession()
	{
		ResumeServer server = await StartServerAsync();
		await using ISshResumableSession session = await ShellAsync();
		ResumeProgram program = await server.NextProgramAsync(Token);
		await LoseAsync(session);
		await server.UntilHeldAsync(1, Token);
		server.Denies = static request => request.RequestName == "shell";

		SshResumeException failure = await Assert.ThrowsAsync<SshResumeException>(async () => await session.ResumeAsync(Token));

		Assert.Equal(SshResumeFailure.Refused, failure.Failure);
		await program.Disposed.WaitAsync(Token);
		await server.UntilHeldAsync(0, Token);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-023")]
	public async Task OrderlyLogout_HoldsNothing()
	{
		ResumeServer server = await StartServerAsync();
		ISshConnection connection = await ConnectRawAsync();
		(ISshChannel _, byte[] secret) = await StartRawAsync(connection);
		ResumeProgram program = await server.NextProgramAsync(Token);

		await connection.DisconnectAsync(SshDisconnectReason.ByApplication, cancellationToken: Token);

		await program.Disposed.WaitAsync(Token);
		await server.UntilHeldAsync(0, Token);
		await RefusedAsync(await ConnectRawAsync(), secret);
	}

	[Fact]
	[Trait("Case", "TC-RESUME-024")]
	public async Task HeldSessionsBeyondTheLimit_EndAtOnce()
	{
		ResumeServer server = await StartServerAsync(new ServerSettings { Options = static options => options.MaximumHeldSessionsPerUser = 2 });
		List<ResumeProgram> programs = [];
		List<Task> writing = [];

		for (int index = 0; index < 3; index++)
		{
			await StartRawAsync(await ConnectRawAsync());
			ResumeProgram program = await server.NextProgramAsync(Token);
			programs.Add(program);
			writing.Add(program.Stream.WriteAsync(new byte[4 * 1024 * 1024], Token).AsTask());
		}

		Network.Cut();

		await server.UntilHeldAsync(2, Token);
		await Task.WhenAny(programs.Select(static program => program.Disposed)).WaitAsync(Token);
		Assert.Single(programs, static program => program.Disposed.IsCompleted);
		Assert.Equal(2, writing.Zip(programs).Count(static pair => !pair.Second.Disposed.IsCompleted && !pair.First.IsCompleted));
	}

	private async Task<bool> ConnectsAsync(int port)
	{
		using TcpClient client = new();

		try
		{
			await client.ConnectAsync(IPAddress.Loopback, port, Token);

			return true;
		}
		catch (SocketException)
		{
			return false;
		}
	}
}
