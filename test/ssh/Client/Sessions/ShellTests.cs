// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Sessions;

/// <summary>Shells, their terminal and what can be sent to them (RFC 4254 sections 6 and 8, RFC 4335).</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed class ShellTests : IDisposable
{
	private const byte CONTROL_CHARACTER_INTERRUPT = 1;
	private const byte CANONICAL_MODE = 51;
	private const byte ECHO_MODE = 53;

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SshSessionClient _sessions = new();

	public ShellTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-001")]
	public async Task Shell_CarriesInputAndOutput()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);

		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, cancellationToken: Token);
		await program.Channel.Stream.WriteAsync("whoami\n"u8.ToArray(), Token);
		await program.Channel.Stream.FlushAsync(Token);

		ReceivedRequest request = await fixture.Program.NextRequestAsync(Token);
		Assert.Equal(SshSessionRequestNames.SHELL, request.Name);
		Assert.True(request.WantReply);
		Assert.Empty(request.Data);
		Assert.Equal("whoami\n", await SessionFixture.ReadTextAsync(server.Stream, "whoami\n", Token));
		await server.Stream.WriteAsync("tester\n"u8.ToArray(), Token);
		await server.Stream.FlushAsync(Token);
		Assert.Equal("tester\n", await SessionFixture.ReadTextAsync(program.Channel.Stream, "tester\n", Token));
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-002")]
	public async Task RefusedShell_Fails()
	{
		ProgramDouble refusing = new() { Accepts = static request => request.Name != SshSessionRequestNames.SHELL };
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, refusing);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await Assert.ThrowsAnyAsync<SshException>(() => _sessions.StartShellAsync(channel, cancellationToken: Token).AsTask());
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-005")]
	public async Task Terminal_IsAskedForBeforeTheShell()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);

		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, Terminal(new SshTerminalMode(ECHO_MODE, 1)), Token);

		ReceivedRequest terminal = await fixture.Program.NextRequestAsync(Token);
		Assert.Equal(SshSessionRequestNames.PSEUDO_TERMINAL, terminal.Name);
		Assert.True(terminal.WantReply);
		PeerDataReader reader = new(terminal.Data);
		Assert.Equal("xterm", reader.ReadText());
		Assert.Equal([100U, 40U, 800U, 600U], [reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32()]);
		Assert.Equal([ECHO_MODE, 0, 0, 0, 1, 0], reader.ReadString().ToArray());
		Assert.Equal(SshSessionRequestNames.SHELL, (await fixture.Program.NextRequestAsync(Token)).Name);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-006")]
	public async Task FlagAndControlModes_ArriveUnchanged()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);
		SshSessionRequest request = Terminal(
			new SshTerminalMode(ECHO_MODE, 1),
			new SshTerminalMode(CANONICAL_MODE, 0),
			new SshTerminalMode(CONTROL_CHARACTER_INTERRUPT, 255));

		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, request, Token);

		PeerDataReader reader = new((await fixture.Program.NextRequestAsync(Token)).Data);
		reader.ReadText();
		reader.ReadUInt32();
		reader.ReadUInt32();
		reader.ReadUInt32();
		reader.ReadUInt32();
		Assert.Equal(
			[ECHO_MODE, 0, 0, 0, 1, CANONICAL_MODE, 0, 0, 0, 0, CONTROL_CHARACTER_INTERRUPT, 0, 0, 0, 255, 0],
			reader.ReadString().ToArray());
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-007")]
	public async Task RefusedTerminal_StopsTheStart()
	{
		ProgramDouble refusing = new() { Accepts = static request => request.Name != SshSessionRequestNames.PSEUDO_TERMINAL };
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, refusing);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);

		await Assert.ThrowsAnyAsync<SshException>(() => _sessions.StartShellAsync(channel, Terminal(), Token).AsTask());

		// A request of the channel arrives before its close does.
		await channel.DisposeAsync();
		await server.Closed.WaitAsync(Token);
		Assert.Equal([SshSessionRequestNames.PSEUDO_TERMINAL], fixture.Program.TakeRequests().Select(static request => request.Name));
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-008")]
	public async Task RefusedVariable_DoesNotStopTheStart()
	{
		ProgramDouble refusing = new()
		{
			Accepts = static request => request.Name != SshSessionRequestNames.ENVIRONMENT || new PeerDataReader(request.Data).ReadText() != "LANG",
		};
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, refusing);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);
		SshSessionRequest request = new() { Environment = new Dictionary<string, string> { ["LANG"] = "C.UTF-8", ["TERM_PROGRAM"] = "tests" } };

		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, request, Token);

		List<ReceivedRequest> requests = await fixture.Program.RequestsUpToAsync(SshSessionRequestNames.SHELL, Token);
		Dictionary<string, string> variables = requests
			.Where(static received => received.Name == SshSessionRequestNames.ENVIRONMENT)
			.Select(static received => new PeerDataReader(received.Data))
			.ToDictionary(static reader => reader.ReadText(), static reader => reader.ReadText(), StringComparer.Ordinal);
		Assert.Equal(request.Environment.Count, variables.Count);
		Assert.Equal("C.UTF-8", variables["LANG"]);
		Assert.Equal("tests", variables["TERM_PROGRAM"]);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-016")]
	public async Task FlowControlRequest_IsIgnored()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, cancellationToken: Token);

		await server.SendRequestAsync(new SshRequest(SshSessionRequestNames.FLOW_CONTROL, new byte[] { 1 }, WantReply: false), Token);
		await server.Stream.WriteAsync("still here"u8.ToArray(), Token);
		await server.Stream.FlushAsync(Token);

		Assert.Equal("still here", await SessionFixture.ReadTextAsync(program.Channel.Stream, "still here", Token));
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-017")]
	public async Task Resize_SendsTheWindowChange()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, Terminal(), Token);

		await program.ResizeAsync(new SshTerminalSize(120, 50, 960, 750), Token);

		ReceivedRequest change = (await fixture.Program.RequestsUpToAsync(SshSessionRequestNames.WINDOW_CHANGE, Token))[^1];
		Assert.False(change.WantReply);
		PeerDataReader reader = new(change.Data);
		Assert.Equal([120U, 50U, 960U, 750U], [reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32(), reader.ReadUInt32()]);
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-018")]
	public async Task Signal_IsSentByName()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram program = await _sessions.StartShellAsync(channel, cancellationToken: Token);

		await program.SignalAsync(SshSignalNames.INTERRUPT, Token);

		ReceivedRequest signal = (await fixture.Program.RequestsUpToAsync(SshSessionRequestNames.SIGNAL, Token))[^1];
		Assert.False(signal.WantReply);
		Assert.Equal("INT", new PeerDataReader(signal.Data).ReadText());
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SESSCLIENT-019")]
	public async Task Break_ReportsWhetherTheServerDidIt(bool done)
	{
		ProgramDouble program = new() { Accepts = request => done || request.Name != SshSessionRequestNames.BREAK };
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token, program);
		(ISshChannel channel, ISshChannel _) = await fixture.OpenSessionAsync(Token);
		await using ISshRemoteProgram shell = await _sessions.StartShellAsync(channel, cancellationToken: Token);

		bool broken = await shell.BreakAsync(TimeSpan.FromMilliseconds(500), Token);

		Assert.Equal(done, broken);
		ReceivedRequest request = (await fixture.Program.RequestsUpToAsync(SshSessionRequestNames.BREAK, Token))[^1];
		Assert.True(request.WantReply);
		Assert.Equal(500U, new PeerDataReader(request.Data).ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-SESSCLIENT-022")]
	public async Task DisposingTheShell_ClosesTheChannel()
	{
		await using SessionFixture fixture = await SessionFixture.StartAsync(Token);
		(ISshChannel channel, ISshChannel server) = await fixture.OpenSessionAsync(Token);
		ISshRemoteProgram program = await _sessions.StartShellAsync(channel, cancellationToken: Token);

		await program.DisposeAsync();

		await server.Closed.WaitAsync(Token);
	}

	public void Dispose() => _timeout.Dispose();

	private static SshSessionRequest Terminal(params SshTerminalMode[] modes) => new()
	{
		Terminal = new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(100, 40, 800, 600), Modes = modes },
	};
}
