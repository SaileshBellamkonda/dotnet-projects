// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>Commands: their output and how they end (RFC 4254 sections 5.2, 6.5 and 6.10).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ExecTests : IDisposable
{
	private const string COMMAND = "uptime";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SshSessionClient _sessions = new();

	public ExecTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-003")]
	public async Task Command_IsSentUnchanged()
	{
		const string TEXT = "echo \"$HOME\"; ls | grep 'é€' && true";
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, TEXT, cancellationToken: Token);

		ReceivedRequest request = await fixture.Program.NextRequestAsync(Token);
		Assert.Equal(SshSessionRequestNames.EXEC, request.Name);
		Assert.True(request.WantReply);
		PeerDataReader reader = new(request.Data);
		Assert.Equal(Encoding.UTF8.GetBytes(TEXT), reader.ReadString().ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-004")]
	public async Task RefusedCommand_Fails()
	{
		ProgramDouble refusing = new() { Accepts = static request => request.Name != SshSessionRequestNames.EXEC };
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, refusing);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await Assert.ThrowsAsync<SshException>(() => _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-009")]
	public async Task ExitStatus_IsReported()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await SessionFixture.ExitWithStatusAsync(server, 3, Token);
		await server.CompleteWritesAsync(Token);
		await server.DisposeAsync();

		SshSessionExit exit = await program.Completion.WaitAsync(Token);
		Assert.Equal(3U, exit.ExitStatus);
		Assert.Null(exit.SignalName);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-010")]
	public async Task ExitSignal_IsReported()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await SessionFixture.ExitWithSignalAsync(server, SshSignalNames.TERMINATE, coreDumped: true, "terminated", Token);
		await server.DisposeAsync();

		SshSessionExit exit = await program.Completion.WaitAsync(Token);
		Assert.Null(exit.ExitStatus);
		Assert.Equal(SshSignalNames.TERMINATE, exit.SignalName);
		Assert.True(exit.CoreDumped);
		Assert.Equal("terminated", exit.ErrorMessage);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SESSCLIENT-011")]
	public async Task FirstExitMessage_IsKept(bool statusFirst)
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);
		await server.CompleteWritesAsync(Token);

		if (statusFirst)
		{
			await SessionFixture.ExitWithStatusAsync(server, 3, Token);
			await SessionFixture.ExitWithSignalAsync(server, SshSignalNames.TERMINATE, coreDumped: false, string.Empty, Token);
		}
		else
		{
			await SessionFixture.ExitWithSignalAsync(server, SshSignalNames.TERMINATE, coreDumped: false, string.Empty, Token);
			await SessionFixture.ExitWithStatusAsync(server, 3, Token);
		}

		await server.DisposeAsync();

		SshSessionExit exit = await program.Completion.WaitAsync(Token);
		Assert.Equal(statusFirst ? 3U : null, exit.ExitStatus);
		Assert.Equal(statusFirst ? null : SshSignalNames.TERMINATE, exit.SignalName);
		Assert.False(fixture.Connection.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-012")]
	public async Task CloseWithoutExitMessage_IsAnUnknownEnd()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await server.DisposeAsync();

		SshSessionExit exit = await program.Completion.WaitAsync(Token);
		Assert.Null(exit.ExitStatus);
		Assert.Null(exit.SignalName);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-013")]
	public async Task OutputAfterTheExitStatus_IsDelivered()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await SessionFixture.ExitWithStatusAsync(server, 0, Token);
		await server.Stream.WriteAsync("late output"u8.ToArray(), Token);
		await server.DisposeAsync();

		await program.Completion.WaitAsync(Token);
		using MemoryStream output = new();
		await program.Channel.Stream.CopyToAsync(output, Token);
		Assert.Equal("late output"u8.ToArray(), output.ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-014")]
	public async Task StandardError_ArrivesOnItsOwnStream_FromTheStart()
	{
		ProgramDouble writing = new()
		{
			BeforeAnswer = static async (server, _, token) =>
			{
				Stream errors = server.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
				await errors.WriteAsync("warning"u8.ToArray(), token);
				await errors.FlushAsync(token);
				await server.Stream.WriteAsync("result"u8.ToArray(), token);
				await server.Stream.FlushAsync(token);
			},
		};
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, writing);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		Stream standardError = program.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
		Assert.Equal("warning", await SessionFixture.ReadTextAsync(standardError, "warning", Token));
		Assert.Equal("result", await SessionFixture.ReadTextAsync(program.Channel.Stream, "result", Token));
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-015")]
	public async Task LargeOutputOnBothStreams_ArrivesInFull()
	{
		byte[] block = new byte[8 * 1024 * 1024];
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		Task written = Task.WhenAll(
			server.Stream.WriteAsync(block, Token).AsTask(),
			server.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).WriteAsync(block, Token).AsTask());
		Task<long> output = CountAsync(program.Channel.Stream);
		Task<long> errors = CountAsync(program.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR));
		await written;
		await server.DisposeAsync();

		Assert.Equal(block.Length, await output);
		Assert.Equal(block.Length, await errors);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-020")]
	public async Task LostConnection_FailsTheResult()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await fixture.ServerConnection.DisconnectAsync(cancellationToken: Token);

		await Assert.ThrowsAsync<SshDisconnectedException>(() => program.Completion.WaitAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-022")]
	public async Task DisposedProgram_HasAnUnknownEnd()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await program.DisposeAsync();
		await server.DisposeAsync();

		SshSessionExit exit = await program.Completion.WaitAsync(Token);
		Assert.Null(exit.ExitStatus);
		Assert.Null(exit.SignalName);
	}

	// What the server reported holds, however the connection ends afterwards.
	[Fact]
	[Trait("Case", "TC-SESSCLIENT-020")]
	public async Task ExitStatusBeforeTheConnectionIsLost_IsReported()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);

		await SessionFixture.ExitWithStatusAsync(server, 3, Token);
		await fixture.ServerConnection.DisconnectAsync(cancellationToken: Token);

		SshSessionExit exit = await program.Completion.WaitAsync(Token);
		Assert.Equal(3U, exit.ExitStatus);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-021")]
	public async Task CancelledStart_ClosesTheChannel()
	{
		TaskCompletionSource answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ProgramDouble silent = new() { BeforeAnswer = (_, _, token) => answer.Task.WaitAsync(token) };
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, silent);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		Task<ISshRemoteProgram> start = _sessions.StartCommandAsync(channel, COMMAND, cancellationToken: caller.Token).AsTask();
		await fixture.Program.NextRequestAsync(Token);

		await caller.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => start);
		answer.SetResult();
		await server.Closed.WaitAsync(Token);
	}

	public void Dispose() => _timeout.Dispose();

	private async Task<long> CountAsync(Stream stream)
	{
		byte[] buffer = new byte[64 * 1024];
		long total = 0;
		int read;

		while ((read = await stream.ReadAsync(buffer, Token)) > 0)
		{
			total += read;
		}

		return total;
	}
}
