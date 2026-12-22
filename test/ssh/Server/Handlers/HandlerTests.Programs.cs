// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>What a running program is told, and what it sends back.</summary>
public sealed partial class HandlerTests
{
	[Fact]
	[Trait("Case", "TC-SESSION-014")]
	public async Task WindowChange_WithATerminal_ResizesWithoutAReply()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);
		await RequestTerminalAsync(session);
		ProgramDouble program = await StartShellAsync(session);

		await session.RequestAsync(SshSessionRequestNames.WINDOW_CHANGE, wantReply: false, Token, static data => data.WriteUInt32(132).WriteUInt32(50).WriteUInt32(0).WriteUInt32(0));
		await Waiting.UntilAsync(() => !program.Resizes.IsEmpty, Token);

		Assert.Equal(new SshTerminalSize(132, 50), Assert.Single(program.Resizes));
		await AssertNoReplyBeforeCloseAsync(session, program);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-015")]
	public async Task WindowChange_WithoutATerminal_IsIgnored()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);
		await StartRawAsync(session, "uptime");
		ProgramDouble program = Assert.Single(_handlers.Started);

		await session.RequestAsync(SshSessionRequestNames.WINDOW_CHANGE, wantReply: false, Token, static data => data.WriteUInt32(132).WriteUInt32(50).WriteUInt32(0).WriteUInt32(0));
		// Requests of a channel are handled in order, so the window change is done once this one is answered.
		await session.RequestAsync("made-up@tests.invalid", wantReply: true, Token);
		Assert.Equal(SshMessageNumbers.CHANNEL_FAILURE, (await session.NextAsync(Token)).Number);

		Assert.Empty(program.Resizes);
		await AssertNoReplyBeforeCloseAsync(session, program);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-026")]
	public async Task Signal_ReachesTheProgramWithoutAReply()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);
		ProgramDouble program = await StartShellAsync(session);

		await SignalAsync(session, SshSignalNames.TERMINATE);
		await Waiting.UntilAsync(() => !program.Signals.IsEmpty, Token);

		Assert.Equal(SshSignalNames.TERMINATE, Assert.Single(program.Signals));
		await AssertNoReplyBeforeCloseAsync(session, program);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-027")]
	public async Task Signal_UnknownOrUnsupported_IsIgnoredWithoutAReply()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);
		ProgramDouble program = await StartShellAsync(session);

		await SignalAsync(session, "NOPE");
		await SignalAsync(session, "USR1");
		await SignalAsync(session, SshSignalNames.TERMINATE);
		await Waiting.UntilAsync(() => program.Signals.Contains(SshSignalNames.TERMINATE), Token);

		Assert.DoesNotContain("NOPE", program.Signals);
		await AssertNoReplyBeforeCloseAsync(session, program);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-028")]
	public async Task Signal_OnOneChannel_LeavesTheOtherProgramAlone()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel first = await OpenAsync(client);
		await using ISshChannel second = await OpenAsync(client);
		Assert.True(await first.SendRequestAsync(SshSessionRequests.Command("first"), Token));
		Assert.True(await second.SendRequestAsync(SshSessionRequests.Command("second"), Token));
		ProgramDouble signalled = Assert.Single(_handlers.Started, static program => program.Command == "first");
		ProgramDouble other = Assert.Single(_handlers.Started, static program => program.Command == "second");

		await first.SendRequestAsync(SshSessionRequests.Signal(SshSignalNames.TERMINATE), Token);
		await Waiting.UntilAsync(() => !signalled.Signals.IsEmpty, Token);

		Assert.Empty(other.Signals);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-029")]
	public async Task Program_Ending_SendsItsStatusThenEofAndClose()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);
		ProgramDouble program = await StartShellAsync(session);

		program.End(new SshSessionExit { ExitStatus = 3 });
		IReadOnlyList<SshMessage> seen = await session.UntilClosedAsync(Token);

		Assert.Equal([SshMessageNumbers.CHANNEL_REQUEST, SshMessageNumbers.CHANNEL_EOF, SshMessageNumbers.CHANNEL_CLOSE], seen.Select(static message => message.Number));
		PeerDataReader exit = ReadExit(seen[0], "exit-status");
		Assert.Equal(3u, exit.ReadUInt32());
	}

	[Fact]
	[Trait("Case", "TC-SESSION-030")]
	public async Task Program_KilledBySignal_SendsTheSignalWithoutItsPrefix()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);
		ProgramDouble program = await StartShellAsync(session);

		program.End(new SshSessionExit { SignalName = SshSignalNames.TERMINATE, CoreDumped = true, ErrorMessage = "killed" });
		IReadOnlyList<SshMessage> seen = await session.UntilClosedAsync(Token);

		PeerDataReader exit = ReadExit(seen[0], "exit-signal");
		Assert.Equal("TERM", exit.ReadText());
		Assert.True(exit.ReadBoolean());
		Assert.Equal("killed", exit.ReadText());
	}

	[Fact]
	[Trait("Case", "TC-SESSION-034")]
	public async Task Program_ErrorOutput_ArrivesOnItsOwnStream()
	{
		_handlers.Run = static async program =>
		{
			await program.Session.Channel.Stream.WriteAsync("out"u8.ToArray());
			await program.Session.Channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).WriteAsync("err"u8.ToArray());

			return new SshSessionExit { ExitStatus = 0 };
		};
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Stream errors = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command("both"), Token));

		Assert.Equal("out", await ReadAsync(channel.Stream));
		Assert.Equal("err", await ReadAsync(errors));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-035")]
	public async Task Program_LargeOutputOnBothStreams_IsDrainedTogether()
	{
		byte[] output = RandomNumberGenerator.GetBytes(8 * 1024 * 1024);
		byte[] error = RandomNumberGenerator.GetBytes(8 * 1024 * 1024);
		_handlers.Run = async program =>
		{
			ISshChannel channel = program.Session.Channel;
			await Task.WhenAll(
				channel.Stream.WriteAsync(output).AsTask(),
				channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR).WriteAsync(error).AsTask());

			return new SshSessionExit { ExitStatus = 0 };
		};
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Stream errors = channel.GetExtendedDataStream(SshExtendedDataTypes.STANDARD_ERROR);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command("flood"), Token));

		using MemoryStream received = new();
		using MemoryStream receivedErrors = new();
		await Task.WhenAll(channel.Stream.CopyToAsync(received, Token), errors.CopyToAsync(receivedErrors, Token));

		Assert.True(output.AsSpan().SequenceEqual(received.ToArray()));
		Assert.True(error.AsSpan().SequenceEqual(receivedErrors.ToArray()));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[Trait("Case", "TC-SESSION-036")]
	public async Task Break_WithAReply_SaysWhetherOneWasDone(bool done)
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		ProgramDouble program = Assert.Single(_handlers.Started);
		program.BreakDone = done;

		bool answered = await channel.SendRequestAsync(SshSessionRequests.Break(TimeSpan.FromMilliseconds(500)), Token);

		Assert.Equal(done, answered);
		Assert.Equal(TimeSpan.FromMilliseconds(500), Assert.Single(program.Breaks));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-039")]
	public async Task Break_OnAPseudoTerminal_IsPassedToTheProgram()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100" }), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Break(TimeSpan.Zero), Token));

		Assert.Equal(TimeSpan.Zero, Assert.Single(Assert.Single(_handlers.Started).Breaks));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-040")]
	public async Task Break_DeniedByThePolicy_FailsAndInterruptsNothing()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers, static request => request.RequestName != "break");
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Break(TimeSpan.FromMilliseconds(500)), Token));

		Assert.Empty(Assert.Single(_handlers.Started).Breaks);
	}

	private static PeerDataReader ReadExit(SshMessage message, string name)
	{
		Assert.Equal(SshMessageNumbers.CHANNEL_REQUEST, message.Number);
		PeerDataReader reader = new(message.Body);
		reader.ReadUInt32();
		Assert.Equal(name, reader.ReadText());
		Assert.False(reader.ReadBoolean());

		return reader;
	}

	private async Task RequestTerminalAsync(RawSession session)
	{
		await session.RequestAsync(
			SshSessionRequestNames.PSEUDO_TERMINAL,
			wantReply: true,
			Token,
			static data => data.WriteString("vt100").WriteUInt32(80).WriteUInt32(24).WriteUInt32(0).WriteUInt32(0).WriteString([0]));
		Assert.Equal(SshMessageNumbers.CHANNEL_SUCCESS, (await session.NextAsync(Token)).Number);
	}

	private async Task<ProgramDouble> StartShellAsync(RawSession session)
	{
		await session.RequestAsync(SshSessionRequestNames.SHELL, wantReply: true, Token);
		Assert.Equal(SshMessageNumbers.CHANNEL_SUCCESS, (await session.NextAsync(Token)).Number);

		return Assert.Single(_handlers.Started);
	}

	private Task SignalAsync(RawSession session, string name) =>
		session.RequestAsync(SshSessionRequestNames.SIGNAL, wantReply: false, Token, data => data.WriteString(name));

	/// <summary>Ends the program and checks that no reply is among what the server sends until it closes.</summary>
	private async Task AssertNoReplyBeforeCloseAsync(RawSession session, ProgramDouble program)
	{
		program.End(new SshSessionExit { ExitStatus = 0 });

		IReadOnlyList<SshMessage> seen = await session.UntilClosedAsync(Token);

		Assert.DoesNotContain(seen, static message => message.Number is SshMessageNumbers.CHANNEL_SUCCESS or SshMessageNumbers.CHANNEL_FAILURE);
	}
}
