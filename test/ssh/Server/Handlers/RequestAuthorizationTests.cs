// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Handlers;

/// <summary>That every kind of request is asked of the authorization, and what reaches a program that is granted.</summary>
/// <remarks>Specification: RFC 4254 sections 6.4 to 6.9.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RequestAuthorizationTests : IDisposable
{
	private const string SUBSYSTEM = "echo@tests.invalid";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly SessionHandlers _handlers = new();
	private readonly SubsystemDouble _subsystem = new();
	private readonly ConcurrentQueue<SshAuthorizationRequest> _asked = new();

	public RequestAuthorizationTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Theory]
	[InlineData("pty-req")]
	[InlineData("env")]
	[InlineData("exec")]
	[InlineData("shell")]
	[InlineData("subsystem")]
	[Trait("Case", "TC-SRVAUTH-007")]
	public async Task Request_BeforeTheProgram_WithoutItsGrant_FailsAndDoesNothing(string name)
	{
		await using ServerHost host = await StartAsync(refused: name);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.False(await channel.SendRequestAsync(Request(name), Token));

		Assert.Empty(_handlers.Started);
		Assert.False(_subsystem.Ran);

		if (name is "pty-req" or "env")
		{
			Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
			ISshServerSession session = Assert.Single(_handlers.Started).Session;
			Assert.Null(session.Terminal);
			Assert.Empty(session.Environment);
		}
	}

	[Theory]
	[InlineData("window-change")]
	[InlineData("signal")]
	[InlineData("break")]
	[Trait("Case", "TC-SRVAUTH-007")]
	public async Task Request_ToARunningProgram_WithoutItsGrant_NeverReachesIt(string name)
	{
		await using ServerHost host = await StartAsync(refused: name);
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Assert.True(await channel.SendRequestAsync(Request("pty-req"), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));
		ProgramDouble program = Assert.Single(_handlers.Started);

		// Window changes and signals want no reply; the requests of a channel are served in order.
		await channel.SendRequestAsync(Request(name) with { WantReply = false }, Token);
		Assert.False(await channel.SendRequestAsync(new SshRequest("made-up@tests.invalid", default, WantReply: true), Token));

		Assert.Empty(program.Resizes);
		Assert.Empty(program.Signals);
		Assert.Empty(program.Breaks);
	}

	[Fact]
	[Trait("Case", "TC-SRVAUTH-009")]
	public async Task Policy_IsToldWhatEachRequestNames()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		await using ISshChannel second = await OpenAsync(client);

		foreach (string name in (string[])["env", "shell", "signal"])
		{
			await channel.SendRequestAsync(Request(name), Token);
		}

		// The signal asks for no reply, and the two channels are served side by side: wait for it before the next request.
		await Waiting.UntilAsync(() => !_handlers.Started.Single().Signals.IsEmpty, Token);
		Assert.True(await second.SendRequestAsync(Request("subsystem"), Token));

		Assert.Equal(
			[("env", "LANG"), ("shell", null), ("signal", "TERM"), ("subsystem", SUBSYSTEM)],
			_asked.Where(static request => request.Kind == SshAuthorizationKind.ChannelRequest).Select(static request => (request.RequestName, request.Target)));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-022")]
	public async Task SessionEnvironment_AddsToWhatTheClientSet_AndWinsOverIt()
	{
		await using ServerHost host = await StartAsync(configure: builder =>
			builder.AddSessionEnvironment(ServerHost.OWNER, "test", new Variables(("LANG", "C"), ("GIVEN_TO", "session"))));
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Assert.True(await channel.SendRequestAsync(Request("env"), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("KEPT", "as sent"), Token));

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		IReadOnlyDictionary<string, string> seen = Assert.Single(_handlers.Started).Session.Environment;
		Assert.Equal(["GIVEN_TO=session", "KEPT=as sent", "LANG=C"], seen.Select(static pair => $"{pair.Key}={pair.Value}").Order(StringComparer.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SESSION-024")]
	public async Task Environment_AtTheLimit_StillTakesANewValueForAVariableItHas()
	{
		await using ServerHost host = await StartAsync(configure: builder =>
			builder.UpdateSessionOptions(ServerHost.OWNER, static options => options.MaximumEnvironmentVariables = 1));
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("A", "first"), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("A", "second"), Token));
		Assert.False(await channel.SendRequestAsync(SshSessionRequests.EnvironmentVariable("B", "value"), Token));
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.Equal("second", Assert.Single(_handlers.Started).Session.Environment["A"]);
	}

	[Fact]
	[Trait("Case", "TC-SESSION-014")]
	public async Task WindowChange_BeforeTheProgram_IsTheSizeItStartsWith()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);
		Assert.True(await channel.SendRequestAsync(Request("pty-req"), Token));

		await channel.SendRequestAsync(SshSessionRequests.WindowChange(new SshTerminalSize(132, uint.MaxValue)), Token);
		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Shell(), Token));

		ProgramDouble program = Assert.Single(_handlers.Started);
		Assert.Equal(new SshTerminalSize(132, 32767), program.Session.Terminal?.Size);
		Assert.Empty(program.Resizes);
	}

	[Theory]
	[InlineData(64, true)]
	[InlineData(65, false)]
	[Trait("Case", "TC-SESSION-013")]
	public async Task PseudoTerminal_WithATypeTooLong_IsRefused(int length, bool accepted)
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		bool answer = await channel.SendRequestAsync(
			SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = new string('t', length) }),
			Token);

		Assert.Equal(accepted, answer);
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-001")]
	public async Task RequestHandler_OfTheConsumer_TakesThePlaceOfTheBuiltInOne()
	{
		RefusingHandler own = new("env");
		await using ServerHost host = await StartAsync(configure: builder =>
			builder.ConfigureChannels(channels => channels.AddChannelRequestHandler(ServerHost.OWNER, own)));
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel channel = await OpenAsync(client);

		Assert.False(await channel.SendRequestAsync(Request("env"), Token));

		Assert.Equal(1, own.Calls);
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-001")]
	public async Task Forwarding_WithoutAHandler_IsRefused_WhateverThePolicySays()
	{
		await using ServerHost host = await StartAsync();
		await using ClientPeer client = await LoginAsync(host);
		byte[] target = new PeerDataWriter().WriteString("192.0.2.1").WriteUInt32(80).WriteString("192.0.2.2").WriteUInt32(5000).ToArray();
		byte[] address = new PeerDataWriter().WriteString("localhost").WriteUInt32(8080).ToArray();

		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await client.Connection.OpenChannelAsync("direct-tcpip", new SshChannelOptions { Data = target }, Token));
		SshRequestReply reply = await client.Connection.SendGlobalRequestAsync(new SshRequest("tcpip-forward", address, WantReply: true), Token);

		Assert.False(reply.Succeeded);
	}

	[Fact]
	[Trait("Case", "TC-SRVHANDLER-002")]
	public async Task Subsystem_ThatFails_ClosesItsChannelAlone()
	{
		_subsystem.Body = static async (channel, token) =>
		{
			await channel.Stream.ReadExactlyAsync(new byte[1], token);

			throw new InvalidOperationException("subsystem-fault");
		};
		await using ServerHost host = await StartAsync();
		await using ClientPeer client = await LoginAsync(host);
		await using ISshChannel failing = await OpenAsync(client);
		await using ISshChannel other = await OpenAsync(client);
		Assert.True(await failing.SendRequestAsync(Request("subsystem"), Token));

		await failing.Stream.WriteAsync(new byte[] { 1 }, Token);
		await failing.Closed.WaitAsync(Token);

		Assert.True(await other.SendRequestAsync(SshSessionRequests.Command("uptime"), Token));
	}

	private static SshRequest Request(string name) => name switch
	{
		"pty-req" => SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "vt100" }),
		"env" => SshSessionRequests.EnvironmentVariable("LANG", "de_DE.UTF-8"),
		"exec" => SshSessionRequests.Command("uptime"),
		"shell" => SshSessionRequests.Shell(),
		"subsystem" => SshSessionRequests.Subsystem(SUBSYSTEM),
		"window-change" => SshSessionRequests.WindowChange(new SshTerminalSize(100, 30)),
		"signal" => SshSessionRequests.Signal(SshSignalNames.TERMINATE),
		_ => SshSessionRequests.Break(TimeSpan.FromMilliseconds(500)),
	};

	// Everything is granted but the requests of one name.
	private Task<ServerHost> StartAsync(string? refused = null, Action<ISshServerBuilder>? configure = null) => HandlerHost.StartAsync(
		Token,
		_handlers,
		request =>
		{
			_asked.Enqueue(request);

			return refused is null || request.RequestName != refused;
		},
		builder =>
		{
			builder.ConfigureChannels(channels => channels.AddSubsystem(ServerHost.OWNER, _subsystem));
			configure?.Invoke(builder);
		});

	private Task<ClientPeer> LoginAsync(ServerHost host) => ClientPeer.LoginAsync(host.Listener.Connect(), Token);

	private Task<ISshChannel> OpenAsync(ClientPeer client) =>
		client.Connection.OpenChannelAsync("session", cancellationToken: Token).AsTask();

	private sealed class SubsystemDouble : ISshSubsystem
	{
		public string Name => SUBSYSTEM;

		public bool Ran { get; private set; }

		/// <summary>Gets or sets what the accepted subsystem does; it echoes its input without one.</summary>
		public Func<ISshChannel, CancellationToken, Task>? Body { get; set; }

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			Ran = true;
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);

			await (Body is null
				? channel.Stream.CopyToAsync(channel.Stream, cancellationToken)
				: Body(channel, cancellationToken)).ConfigureAwait(false);
		}
	}

	private sealed class Variables(params (string Name, string Value)[] given) : ISshSessionEnvironmentSource
	{
		public ValueTask<IReadOnlyDictionary<string, string>> GetVariablesAsync(ISshServerSession session, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<IReadOnlyDictionary<string, string>>(given.ToDictionary(static pair => pair.Name, static pair => pair.Value, StringComparer.Ordinal));
	}

	private sealed class RefusingHandler(string name) : ISshChannelRequestHandler
	{
		private int _calls;

		public string ChannelType => "session";

		public string RequestName => name;

		public int Calls => Volatile.Read(ref _calls);

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref _calls);

			return ValueTask.FromResult(false);
		}
	}
}
