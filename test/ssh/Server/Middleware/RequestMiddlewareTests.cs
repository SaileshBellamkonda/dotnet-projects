// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Policy;
using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Server.Middleware;

/// <summary>The middleware of channels, sessions, requests and subsystems.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Doubles live as long as the server of the test.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RequestMiddlewareTests : IDisposable
{
	private const string NO_CUSTOM_CHANNEL = "The handler of a consumer's channel does not run in a network process, so nothing is asked on it.";
	private const string CUSTOM = "custom@tests.invalid";
	private const string OWN = "own@tests.invalid";
	private const string PING = "ping@tests.invalid";
	private const string GLOBAL = "global@tests.invalid";
	private const string SUBSYSTEM = "tool@tests.invalid";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshRequestMiddlewareContext> _probe = new();
	private readonly Consumers _consumers = new();

	public RequestMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWREQ-001")]
	public async Task EachRequest_RunsTheMiddlewareOnce_WithTheUserKindAndName()
	{
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await LoginAsync(server);

		await SendEachAsync(server, client, expected: true);

		string[] expected =
			[
				"ChannelOpen session", "ChannelRequest env", "ChannelRequest pty-req", "ChannelRequest shell",
				"ChannelRequest window-change", "ChannelRequest signal", "ChannelRequest break",
				"ChannelOpen session", "ChannelRequest exec",
				"ChannelOpen " + CUSTOM, "ChannelRequest " + PING, "GlobalRequest " + GLOBAL,
				"ChannelOpen session", "ChannelRequest subsystem",
			];
		Assert.Equal(
			expected.Where(static entry => !SeparatedTestServers.Asked || entry != "ChannelRequest " + PING),
			_probe.Seen.Select(static seen => $"{seen.Kind} {seen.Name}"));
		Assert.All(_probe.Seen, static seen => Assert.Equal(ClientPeer.USER, seen.User.UserName));
	}

	[Theory]
	[InlineData("session")]
	[InlineData("env")]
	[InlineData("pty-req")]
	[InlineData("shell")]
	[InlineData("window-change")]
	[InlineData("signal")]
	[InlineData("break")]
	[InlineData("exec")]
	[InlineData(CUSTOM)]
	[InlineData(PING)]
	[InlineData(GLOBAL)]
	[InlineData("subsystem")]
	[Trait("Case", "TC-MWREQ-002")]
	public async Task EachKind_CanBeRefused(string refused)
	{
		Assert.SkipWhen(SeparatedTestServers.Asked && refused == PING, NO_CUSTOM_CHANNEL);
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await LoginAsync(server);
		_probe.Refuses = context => context.Name == refused;

		await SendEachAsync(server, client, expected: false, refused);

		Assert.NotEmpty(server.Trail.Refusals());
		Assert.DoesNotContain(server.Trail.Events, text => text.EndsWith("policy-decision/" + refused, StringComparison.Ordinal) && !text.EndsWith("Denied", StringComparison.Ordinal));

		switch (refused)
		{
			case "shell":
				Assert.DoesNotContain("command/shell", server.Trail.Events);
				break;
			case "exec":
				Assert.DoesNotContain("command date", server.Trail.Events);
				break;
			case "subsystem":
				Assert.DoesNotContain("subsystem " + SUBSYSTEM, server.Trail.Events);
				break;
			default:
				break;
		}

		Assert.DoesNotContain(refused, _consumers.Ran);
		Assert.Equal(refused == "shell" ? 0 : 1, server.Handlers.Started.Count(static program => program.Command is null));
		Assert.Equal(refused == "exec" ? 0 : 1, server.Handlers.Started.Count(static program => program.Command is not null));
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-002")]
	public async Task RefusedEnvironmentVariable_IsNotSet()
	{
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await server.LoginAsync(Token);
		_probe.Refuses = static context => context.Name == "env";
		Probe<SshShellMiddlewareContext> shell = new();
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await session.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token));
		Assert.True(await session.SendRequestAsync(SshSessionRequests.Shell(), Token));

		Assert.DoesNotContain("LANG", Assert.Single(server.Handlers.Started).Session.Environment.Keys);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-003")]
	public async Task Refusal_ProhibitsAnOpen_AndFailsARequestWhileTheConnectionStays()
	{
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		_probe.Refuses = static _ => true;

		SshChannelOpenException refused = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));
		bool request = await session.SendRequestAsync(SshSessionRequests.Command("date"), Token);
		bool global = (await client.Connection.SendGlobalRequestAsync(new SshRequest(GLOBAL, default, WantReply: true), Token)).Succeeded;

		Assert.Equal(SshChannelOpenFailureReason.AdministrativelyProhibited, refused.FailureReason);
		Assert.False(request);
		Assert.False(global);
		_probe.Refuses = static _ => false;
		await using ISshChannel after = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
	}

	[Theory]
	[InlineData("throws")]
	[InlineData("does-not-await")]
	[Trait("Case", "TC-MWREQ-004")]
	public async Task AThrowOrAMissingAwait_Refuses(string behaviour)
	{
		// What follows the one that does not await waits, so that the request has not reached the server yet.
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Probe<SshRequestMiddlewareContext> later = new()
		{
			Behaves = async (context, next, token) =>
			{
				if (context.Name == "exec")
				{
					await release.Task.ConfigureAwait(false);
				}

				await next(context, token).ConfigureAwait(false);
			},
		};
		await using PinnedServer server = await StartAsync(builder => builder.AddProbe(later, "later"));
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		_probe.Behaves = (context, next, token) =>
		{
			if (context.Name != "exec")
			{
				return next(context, token);
			}

			if (behaviour == "throws")
			{
				throw new InvalidOperationException("Broken.");
			}

			_ = next(context, token).AsTask();

			return ValueTask.CompletedTask;
		};

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		release.SetResult();

		_ = Assert.Single(server.Trail.Refusals());
		Assert.DoesNotContain("command date", server.Trail.Events);
		Assert.Empty(server.Handlers.Started);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-005")]
	public async Task ARefusalThatCannotBeRecorded_StillRefuses()
	{
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		_probe.Refuses = static context => context.Name == "exec";
		server.Trail.Rejects = static written => written.Type == SshAuditEventTypes.POLICY_DECISION;

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Empty(server.Handlers.Started);
	}

	[Theory]
	[InlineData("drain")]
	[InlineData("key")]
	[InlineData("policy")]
	[InlineData("approval")]
	[Trait("Case", "TC-MWREQ-006")]
	public async Task ABuiltInRefusal_DoesNotRunTheMiddleware(string check)
	{
		await using PinnedServer server = await StartAsync();
		ClientPeer client = check == "key"
			? await server.LoginWithKeyAsync(Token, ("exec", ""))
			: await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Decides = request => check switch
		{
			"policy" => SshAuthorizationDecision.Deny,
			"approval" => SshAuthorizationDecision.RequireApproval,
			_ => SshAuthorizationDecision.Allow,
		};
		server.Trail.Approves = false;
		_probe.Seen.Clear();

		if (check == "drain")
		{
			await server.DrainAsync(Token);
			_ = await Assert.ThrowsAsync<SshChannelOpenException>(
				async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));
		}
		else
		{
			Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		}

		Assert.Empty(_probe.Seen);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-006")]
	public async Task AKeyThatLimitsSessions_RefusesASessionUnderANameOfItsOwn_WithoutTheMiddleware()
	{
		await using PinnedServer server = await StartAsync(
			builder => builder.Services.AddSingleton<ISshChannelHandler>(new OwnSession(OWN)));
		ClientPeer client = await server.LoginWithKeyAsync(Token, ("exec", ""));
		_probe.Seen.Clear();

		_ = await Assert.ThrowsAsync<SshChannelOpenException>(
			async () => await client.Connection.OpenChannelAsync(OWN, cancellationToken: Token));

		Assert.Empty(_probe.Seen);
		Assert.Contains("policy-decision/channel-open session Denied", server.Trail.Events);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-007")]
	public async Task ARefusalComesAfterTheApproval_AndBeforeTheAllowRecords()
	{
		NotedRecorder recorder = new();
		await using PinnedServer server = await StartAsync(builder => builder.Services.AddSingleton<ISshSessionRecorder>(recorder));
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Decides = static request => request.RequestName == "exec"
			? SshAuthorizationDecision.RequireApproval
			: SshAuthorizationDecision.Allow;
		_probe.Refuses = static context => context.Name == "exec";
		server.Trail.Clear();

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(
			["asked exec date", "asked approver", "policy-decision/approval date", "policy-decision/exec date Denied"],
			server.Trail.All);
		Assert.Equal(0, recorder.Started);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-008")]
	public async Task TheBuilderOrders_BetweenTheChecksAndTheEvent()
	{
		Trail? trail = null;
		Probe<SshRequestMiddlewareContext> first = Noting("first", () => trail!);
		Probe<SshRequestMiddlewareContext> second = Noting("second", () => trail!);
		await using PinnedServer server = await PinnedServer.StartAsync(
			Token,
			builder => builder
				.AddProbe(first, "first")
				.AddProbe(second, "second")
				.UseMiddleware(pipeline => pipeline.For<SshRequestMiddlewareContext>(block => block.Use(Probes.Named("second")).Use(Probes.Named("first")))));
		trail = server.Trail;
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		server.Trail.Clear();

		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));

		Assert.Equal(["asked exec date", "second", "first", "command date"], server.Trail.All);
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-009")]
	public async Task NextReturns_WhenTheRequestIsAnswered()
	{
		TaskCompletionSource returned = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
		_probe.Behaves = async (context, next, token) =>
		{
			await next(context, token).ConfigureAwait(false);

			if (context.Name == "exec")
			{
				returned.SetResult();
			}
		};

		Assert.True(await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		await returned.Task.WaitAsync(Token);

		Assert.False(Assert.Single(server.Handlers.Started).Completion.IsCompleted);
	}

	[Theory]
	[InlineData("subsystem")]
	[InlineData(CUSTOM)]
	[Trait("Case", "TC-MWREQ-009")]
	public async Task NextReturns_WhileAHandlerThatGoesOnStillRuns(string name)
	{
		TaskCompletionSource returned = new(TaskCreationOptions.RunContinuationsAsynchronously);
		await using PinnedServer server = await StartAsync();
		ClientPeer client = await server.LoginAsync(Token);
		_probe.Behaves = async (context, next, token) =>
		{
			await next(context, token).ConfigureAwait(false);

			if (context.Name == name)
			{
				returned.SetResult();
			}
		};

		if (name == CUSTOM)
		{
			await using ISshChannel channel = await client.Connection.OpenChannelAsync(CUSTOM, cancellationToken: Token);
			await returned.Task.WaitAsync(Token);
		}
		else
		{
			await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);
			Assert.True(await session.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM), Token));
			await returned.Task.WaitAsync(Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-MWREQ-035")]
	public async Task NoEventOfARefusalHoldsTheSecretOfACommand()
	{
		RecordingLoggerFactory loggers = new();
		Probe<SshCommandMiddlewareContext> commands = new() { Refuses = static _ => true };
		await using PinnedServer server = await PinnedServer.StartAsync(
			Token,
			builder => builder.AddProbe(commands).UseCommandRedactor(ServerHost.OWNER, new SecretRedactor()).Services.AddSingleton<ILoggerFactory>(loggers));
		ClientPeer client = await server.LoginAsync(Token);
		await using ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.False(await session.SendRequestAsync(SshSessionRequests.Command("login hunter2"), Token));

		Assert.NotEmpty(server.Trail.Refusals());
		Assert.DoesNotContain(server.Trail.Written, static written => written.Target?.Contains("hunter2", StringComparison.Ordinal) == true
			|| written.Properties.Values.Any(static value => value.Contains("hunter2", StringComparison.Ordinal)));
		Assert.DoesNotContain(loggers.Entries, static entry => entry.ToString()!.Contains("hunter2", StringComparison.Ordinal));
	}

	private static Probe<SshRequestMiddlewareContext> Noting(string name, Func<Trail> trail) => new()
	{
		Behaves = (context, next, token) =>
		{
			if (context.Name == "exec")
			{
				trail().Note(name);
			}

			return next(context, token);
		},
	};

	// The login is a request of its own, which these tests leave aside.
	private async Task<ClientPeer> LoginAsync(PinnedServer server)
	{
		ClientPeer client = await server.LoginAsync(Token).ConfigureAwait(false);
		_probe.Seen.Clear();

		return client;
	}

	private Task<PinnedServer> StartAsync(Action<ISshServerBuilder>? configure = null) => PinnedServer.StartAsync(
		Token,
		builder =>
		{
			builder.AddProbe(_probe);
			_consumers.Add(builder.Services);
			configure?.Invoke(builder);
		});

	// One of each kind; where one is to be refused, what depends on it is left out.
	private async Task SendEachAsync(PinnedServer server, ClientPeer client, bool expected, string? refused = null)
	{
		SshTerminalRequest terminal = new() { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0), Modes = [] };
		bool Expected(string name) => expected || name != refused;

		if (refused == "session")
		{
			_ = await Assert.ThrowsAsync<SshChannelOpenException>(
				async () => await client.Connection.OpenChannelAsync("session", cancellationToken: Token));
			Assert.DoesNotContain("channel session", server.Trail.Events);
			_probe.Refuses = static _ => false;
		}

		await using (ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token))
		{
			Assert.Equal(Expected("env"), await session.SendRequestAsync(SshSessionRequests.EnvironmentVariable("LANG", "C"), Token));
			Assert.Equal(Expected("pty-req"), await session.SendRequestAsync(SshSessionRequests.PseudoTerminal(terminal), Token));
			Assert.Equal(Expected("shell"), await session.SendRequestAsync(SshSessionRequests.Shell(), Token));
			await session.SendRequestAsync(SshSessionRequests.WindowChange(new SshTerminalSize(100, 30, 0, 0)), Token);
			await session.SendRequestAsync(SshSessionRequests.Signal("INT"), Token);

			// It has a reply, so what had none has been judged once it is answered.
			Assert.Equal(Expected("break") && Expected("shell"), await session.SendRequestAsync(SshSessionRequests.Break(TimeSpan.FromSeconds(1)), Token));
		}

		await using (ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token))
		{
			Assert.Equal(Expected("exec"), await session.SendRequestAsync(SshSessionRequests.Command("date"), Token));
		}

		if (Expected(CUSTOM))
		{
			await using ISshChannel custom = await client.Connection.OpenChannelAsync(CUSTOM, cancellationToken: Token);

			// The stand-in of a network process closes the channel at once.
			if (!SeparatedTestServers.Asked)
			{
				Assert.Equal(Expected(PING), await custom.SendRequestAsync(new SshRequest(PING, default, WantReply: true), Token));
			}
		}
		else
		{
			_ = await Assert.ThrowsAsync<SshChannelOpenException>(
				async () => await client.Connection.OpenChannelAsync(CUSTOM, cancellationToken: Token));
		}

		Assert.Equal(
			Expected(GLOBAL),
			(await client.Connection.SendGlobalRequestAsync(new SshRequest(GLOBAL, default, WantReply: true), Token)).Succeeded);

		await using (ISshChannel session = await client.Connection.OpenChannelAsync("session", cancellationToken: Token))
		{
			Assert.Equal(Expected("subsystem"), await session.SendRequestAsync(SshSessionRequests.Subsystem(SUBSYSTEM), Token));
		}
	}

	// The handlers of a consumer, which note what reached them.
	private sealed class Consumers
	{
		public ConcurrentQueue<string> Ran { get; } = new();

		public void Add(IServiceCollection services)
		{
			_ = services.AddSingleton<ISshChannelHandler>(new NotedChannels(CUSTOM, () => Ran.Enqueue(CUSTOM)));
			_ = services.AddSingleton<ISshChannelRequestHandler>(new NotedRequest(CUSTOM, PING, () => Ran.Enqueue(PING)));
			_ = services.AddSingleton<ISshGlobalRequestHandler>(new Global(() => Ran.Enqueue(GLOBAL)));
			_ = services.AddSingleton<ISshSubsystem>(new Tool(() => Ran.Enqueue("subsystem")));
		}

		private sealed class Global(Action handled) : ISshGlobalRequestHandler
		{
			public string RequestName => GLOBAL;

			public ValueTask<SshRequestReply> HandleAsync(ISshConnection connection, SshRequest request, CancellationToken cancellationToken = default)
			{
				handled();

				return ValueTask.FromResult(new SshRequestReply(Succeeded: true, Data: default));
			}
		}

		private sealed class Tool(Action ran) : ISshSubsystem
		{
			public string Name => SUBSYSTEM;

			public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
			{
				ran();
				await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
				await channel.Closed.ConfigureAwait(false);
			}
		}
	}

	private sealed class OwnSession(string type) : ISshServerSessionChannelHandler
	{
		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
			await channel.Closed.ConfigureAwait(false);
		}
	}

	private sealed class NotedRecorder : ISshSessionRecorder
	{
		public int Started;

		public ValueTask<ISshSessionRecording?> StartAsync(SshRecordingContext context, CancellationToken cancellationToken = default)
		{
			_ = Interlocked.Increment(ref Started);

			return ValueTask.FromResult<ISshSessionRecording?>(null);
		}
	}

	private sealed class SecretRedactor : ISshCommandRedactor
	{
		public string Redact(string command) => command.Replace("hunter2", "***", StringComparison.Ordinal);
	}
}
