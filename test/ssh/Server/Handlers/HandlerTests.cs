// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Handlers;

[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
public sealed partial class HandlerTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SessionHandlers _handlers = new();

	public HandlerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SESSION-001")]
	public async Task Shell_Succeeds_AndInputAndOutputFlow()
	{
		_handlers.Run = static async program =>
		{
			await program.Session.Channel.Stream.CopyToAsync(program.Session.Channel.Stream);

			return new SshSessionExit { ExitStatus = 0 };
		};
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		await channel.Stream.WriteAsync("typed"u8.ToArray(), Token);
		await channel.CompleteWritesAsync(Token);

		Assert.Equal("typed", await ReadAsync(channel.Stream));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-002")]
	public async Task Exec_AllowedCommand_ReachesTheHandlerUnchanged()
	{
		const string COMMAND = "printf '%s\\n' \"gr\u00fc\u00dfe\"";
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers, static request => request.RequestName != "exec" || request.Target == COMMAND);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Command(COMMAND), Token));

		Assert.Equal(COMMAND, Assert.Single(_handlers.Started).Command);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-003")]
	public async Task Exec_DeniedByThePolicy_FailsAndStartsNothing()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers, static request => request.RequestName != "exec");
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command("uptime"), Token));

		Assert.Empty(_handlers.Started);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-004")]
	public async Task Exec_MetacharactersArriveByteForByte_AndANullByteIsRefused()
	{
		const string COMMAND = "echo \"a; rm -rf /\" | $(id) & `x` > y\n";
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel first = await OpenAsync(client);
		await using ISshChannel second = await OpenAsync(client);
		byte[] withNull = new PeerDataWriter().WriteString("uptime\0rm"u8.ToArray()).ToArray();

		Assert.True(await first.SendRequestAsync(SshSessionRequests.Command(COMMAND), Token));
		Assert.False(await second.SendRequestAsync(new SshRequest(SshSessionRequestNames.EXEC, withNull, WantReply: true), Token));

		Assert.Equal(COMMAND, Assert.Single(_handlers.Started).Command);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-008")]
	public async Task Shell_HandlerThrows_FailsThatChannelOnly()
	{
		_handlers.Starting = static (command, _) => command is null ? throw new InvalidOperationException("no shell") : Task.CompletedTask;
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel failing = await OpenAsync(client);
		await using ISshChannel other = await OpenAsync(client);

		Assert.False(await failing.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.True(await other.SendRequestAsync(SshSessionRequests.Command("uptime"), Token));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-009")]
	public async Task Exec_SlowStart_LetsOtherChannelsProgressAndRepliesAfterTheStart()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_handlers.Starting = (command, _) => command == "slow" ? release.Task : Task.CompletedTask;
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel slow = await OpenAsync(client);
		await using ISshChannel quick = await OpenAsync(client);

		Task<bool> pending = slow.SendRequestAsync(SshSessionRequests.Command("slow"), Token).AsTask();
		Assert.True(await quick.SendRequestAsync(SshSessionRequests.Command("quick"), Token));
		Assert.False(pending.IsCompleted);
		release.SetResult();

		Assert.True(await pending);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-042")]
	public async Task Start_WithoutAReplyWanted_ThatFails_ClosesTheChannelWithoutAReply()
	{
		_handlers.Starting = static (_, _) => throw new InvalidOperationException("no shell");
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession session = await RawSession.OpenAsync(client, Token);

		await session.RequestAsync(SshSessionRequestNames.SHELL, wantReply: false, Token);

		IReadOnlyList<SshMessage> seen = await session.UntilClosedAsync(Token);
		Assert.DoesNotContain(seen, static message => message.Number is SshMessageNumbers.CHANNEL_SUCCESS or SshMessageNumbers.CHANNEL_FAILURE);
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-001")]
	public async Task Requests_WithoutAHandler_FailWithoutADisconnect()
	{
		await using ServerHost host = await HandlerHost.StartAsync(Token);
		await using ClientPeer client = await LoginAsync(host);

		SshRequest[] requests =
		[
			SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100" }),
			SshSessionRequests.Shell(),
			SshSessionRequests.Command("uptime"),
			SshSessionRequests.Subsystem("sftp"),
		];

		foreach (SshRequest request in requests)
		{
			await using ISshChannel channel = await OpenAsync(client);
			Assert.False(await channel.SendRequestAsync(request, Token));
		}

		SshRequestReply reply = await client.Connection.SendGlobalRequestAsync(new SshRequest("made-up@tests.invalid", default, WantReply: true), Token);
		Assert.False(reply.Succeeded);
		// A disconnect can follow the reply, so the connection has to outlast a quiet period.
		await Assert.ThrowsAsync<TimeoutException>(() => client.Connection.Closed.WaitAsync(TimeSpan.FromMilliseconds(200), Token));
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-002")]
	public async Task Program_ThatFails_ClosesItsChannelAlone_WithoutAnExitStatus()
	{
		_handlers.Run = static async program =>
		{
			if (program.Command == "faulty")
			{
				await program.Session.Channel.Stream.ReadExactlyAsync(new byte[1]);

				throw new InvalidOperationException("program-fault");
			}

			await program.Session.Channel.Stream.CopyToAsync(program.Session.Channel.Stream);

			return new SshSessionExit { ExitStatus = 0 };
		};
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await AuthenticateAsync(host);
		RawSession faulty = await RawSession.OpenAsync(client, Token, local: 0);
		RawSession other = await RawSession.OpenAsync(client, Token, local: 1);
		await StartRawAsync(faulty, "faulty");
		await StartRawAsync(other, "echo");

		await faulty.WriteAsync([1], Token);
		IReadOnlyList<SshMessage> seen = await faulty.UntilClosedAsync(Token);

		Assert.DoesNotContain(seen, static message => message.Number == SshMessageNumbers.CHANNEL_REQUEST);
		await other.WriteAsync("still"u8.ToArray(), Token);
		SshMessage echoed = await other.NextAsync(Token);
		Assert.Equal(SshMessageNumbers.CHANNEL_DATA, echoed.Number);
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-003")]
	public async Task SlowHandlers_OnSeveralChannels_DoNotHoldUpTheConnection()
	{
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_handlers.Starting = (command, _) => command == "slow" ? release.Task : Task.CompletedTask;
		await using ServerHost host = await HandlerHost.StartAsync(Token, _handlers);
		await using ClientPeer client = await LoginAsync(host);
		List<ISshChannel> channels = [];

		for (int i = 0; i < 4; i++)
		{
			channels.Add(await OpenAsync(client));
		}

		Task<bool>[] pending = [.. channels.Select(channel => channel.SendRequestAsync(SshSessionRequests.Command("slow"), Token).AsTask())];
		await using ISshChannel quick = await OpenAsync(client);
		Assert.True(await quick.SendRequestAsync(SshSessionRequests.Command("quick"), Token));
		Assert.DoesNotContain(pending, static task => task.IsCompleted);
		release.SetResult();

		Assert.All(await Task.WhenAll(pending), Assert.True);
	}

	private Task<ClientPeer> LoginAsync(ServerHost host) => ClientPeer.LoginAsync(host.Listener.Connect(), Token);

	/// <summary>Logs in and leaves the connection layer to the test.</summary>
	private async Task<ClientPeer> AuthenticateAsync(ServerHost host)
	{
		ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		Replies.Success(await client.PasswordAsync(ClientPeer.USER, ServerHost.PASSWORD, Token));

		return client;
	}

	private Task<ISshChannel> OpenAsync(ClientPeer client) =>
		client.Connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();

	private async Task StartRawAsync(RawSession session, string command)
	{
		await session.RequestAsync(SshSessionRequestNames.EXEC, wantReply: true, Token, data => data.WriteString(command));
		Assert.Equal(SshMessageNumbers.CHANNEL_SUCCESS, (await session.NextAsync(Token)).Number);
	}

	private async Task<string> ReadAsync(Stream stream)
	{
		using StreamReader reader = new(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: false, bufferSize: 1024, leaveOpen: true);

		return await reader.ReadToEndAsync(Token);
	}
}
