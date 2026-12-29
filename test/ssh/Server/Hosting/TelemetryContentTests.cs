// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Server.Authorization;
using GoldBull.Ssh.Server.Doubles;
using GoldBull.Ssh.Server.Features;
using GoldBull.Ssh.Server.Handlers;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>What each span and metric of the server says, and what no log, span or metric may say.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Collection(TelemetryGroup.NAME)]
public sealed class TelemetryContentTests : IDisposable
{
	private const string ATTEMPTS = "ssh.server.authentication.attempts ssh.auth.method=";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TelemetryContentTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-SRVTEL-001")]
	public async Task Session_IsMeasuredAndTracedStepByStep()
	{
		using TelemetryRecorder telemetry = new();
		using ActivitySource outer = new("tests.outer");
		using ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == "tests.outer",
			Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllData,
		};
		ActivitySource.AddActivityListener(listener);
		using Activity? starting = outer.StartActivity("host start");
		await using ServerHost host = await ServerHost.StartAsync(Token);

		await using (ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token))
		{
			Assert.Equal("ok", await client.RunAsync("ok", Token));
			await client.Connection.DisconnectAsync(cancellationToken: Token);
		}

		await Waiting.UntilAsync(() => Values(telemetry, "ssh.server.connections").Count() == 2, Token);
		Assert.Equal([1, -1], Values(telemetry, "ssh.server.connections"));
		Assert.InRange(Assert.Single(Values(telemetry, "ssh.server.accept.duration")), 0, 20);
		Assert.Contains("ssh.server.accept.duration ", telemetry.Measurements);
		Assert.Contains(ATTEMPTS + "password ssh.auth.result=success", telemetry.Measurements);
		Assert.Contains("ssh.server.channels ssh.channel.type=session", telemetry.Measurements);
		Assert.Contains("ssh.server.sessions ssh.session.request=exec", telemetry.Measurements);
		Assert.Contains(telemetry.Measurements, static text => text.StartsWith("ssh.server.key_exchanges ssh.kex.algorithm=", StringComparison.Ordinal));
		Assert.Equal(
			["ssh.accept", "ssh.authenticate", "ssh.channel.open", "ssh.session.start"],
			telemetry.Stopped.Select(static span => span.OperationName).Order(StringComparer.Ordinal));
		Assert.All(telemetry.Stopped, static span => Assert.Equal(ActivityStatusCode.Unset, span.Status));

		// A connection is no part of the trace the server was started in; its authentication is part of its accept.
		Activity accept = Assert.Single(telemetry.Stopped, static span => span.OperationName == "ssh.accept");
		Assert.Null(accept.Parent);
		Assert.Same(accept, Assert.Single(telemetry.Stopped, static span => span.OperationName == "ssh.authenticate").Parent);
		Assert.All(
			telemetry.Stopped.Where(static span => span.OperationName is "ssh.channel.open" or "ssh.session.start"),
			static span => Assert.Null(span.Parent));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-002")]
	public async Task KeyReExchange_IsCountedOnce()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await client.Connection.SendGlobalRequestAsync(new SshRequest("ready@tests.invalid", default, WantReply: true), Token);
		Assert.Single(Values(telemetry, "ssh.server.key_exchanges"));

		await client.Connection.RequestKeyExchangeAsync(Token);

		await Waiting.UntilAsync(() => Values(telemetry, "ssh.server.key_exchanges").Count() == 2, Token);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-001")]
	public async Task Subsystem_IsCountedOnceItAccepts()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
			builder.Services.AddSingleton<ISshSubsystem>(new AcceptingSubsystem()));
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);
		await using ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token);

		Assert.True(await channel.SendRequestAsync(SshSessionRequests.Subsystem("accepting"), Token));

		await Waiting.UntilAsync(() => telemetry.Measurements.Contains("ssh.server.sessions ssh.session.request=subsystem"), Token);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-001")]
	public async Task ClientThatGivesUp_IsMeasuredAndTracedAsFailed()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);

		await using (ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token))
		{
			Assert.False(await client.TryPasswordAsync(ClientPeer.USER, "wrong", Token));
		}

		await Waiting.UntilAsync(() => telemetry.Stopped.Count == 2, Token);
		Assert.All(telemetry.Stopped, static span =>
		{
			Assert.Equal(ActivityStatusCode.Error, span.Status);
			Assert.Null(span.StatusDescription);
			Assert.NotNull(span.GetTagItem("error.type"));
		});
		Assert.Contains(telemetry.Measurements, static text => text.StartsWith("ssh.server.accept.duration error.type=GoldBull.Ssh.", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData("list", "HostNotAllowedToConnect")]
	[InlineData("rate", "TooManyConnections")]
	[InlineData("policy", "HostNotAllowedToConnect")]
	[Trait("Case", "TC-SRVTEL-001")]
	public async Task RefusedConnection_IsCountedWithItsReason(string by, string reason)
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: builder =>
		{
			if (by == "policy")
			{
				builder.AddAddressPolicy(ServerHost.OWNER, "no", new FaultyAddressPolicy());
			}

			builder.UpdateDefenceOptions(ServerHost.OWNER, defence =>
			{
				if (by == "list")
				{
					defence.DeniedNetworks.Add("192.0.2.0/24");
				}
				else if (by == "rate")
				{
					defence.MaximumNewConnectionsPerSecond = 1;
				}
			});
		});
		await using InMemoryCarrier first = host.Listener.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.1"), 50000));
		await using InMemoryCarrier second = host.Listener.Connect(new IPEndPoint(IPAddress.Parse("192.0.2.2"), 50000));

		Refusal.AssertNoKeyExchange(await Waiting.UntilDroppedAsync(by == "rate" ? second : first, Token));

		await Waiting.UntilAsync(() => telemetry.Measurements.Contains("ssh.server.connections.refused ssh.disconnect.reason=" + reason), Token);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-003")]
	public async Task Failures_OfPlugInsAndClients_AreNamedByTypeAndSayNothingElse()
	{
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, log: log, configure: static builder =>
		{
			builder.UseCommandHandler(ServerHost.OWNER, new FaultyCommands());
			builder.AddAuthorizationPolicy(ServerHost.OWNER, "faulty", new FaultyPolicy());
			builder.Services.AddSingleton<ISshSubsystem>(new FaultySubsystem());
			builder.Services.AddSingleton<ISshChannelRequestHandler>(new FaultyReplyHandler());
		});
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);
		Assert.False(await client.TryPasswordAsync("canary-user", "canary-password", Token));
		Assert.True(await client.TryPasswordAsync("canary-user", ServerHost.PASSWORD, Token));
		client.StartConnection("canary-user");

		await using (ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token))
		{
			Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command("canary-command-refused-by-policy"), Token));
			Assert.False(await channel.SendRequestAsync(SshSessionRequests.Command("canary-command-that-cannot-start"), Token));
			Assert.True(await channel.SendRequestAsync(new SshRequest(FaultyReplyHandler.NAME, default, WantReply: true), Token));
		}

		await using (ISshChannel channel = await client.StartCommandAsync("canary-command-that-fails-later", Token))
		{
			await channel.Closed.WaitAsync(Token);
		}

		await using (ISshChannel channel = await client.Connection.OpenChannelAsync("session", cancellationToken: Token))
		{
			Assert.False(await channel.SendRequestAsync(SshSessionRequests.Subsystem("faulty"), Token));
		}

		await client.Connection.DisconnectAsync(SshDisconnectReason.ByApplication, "canary-goodbye", Token);
		await Waiting.UntilAsync(() => host.Connections.List().Count == 0, Token);

		const string FAULT = "error.type=System.InvalidOperationException";
		Assert.Contains("ssh.server.sessions ssh.session.request=exec error.type=refused", telemetry.Measurements);
		Assert.Contains("ssh.server.sessions ssh.session.request=exec " + FAULT, telemetry.Measurements);
		Assert.Contains("ssh.server.sessions ssh.session.request=subsystem " + FAULT, telemetry.Measurements);
		Assert.DoesNotContain("ssh.server.sessions ssh.session.request=subsystem", telemetry.Measurements);
		Assert.Contains(ATTEMPTS + "password ssh.auth.result=failure", telemetry.Measurements);
		Assert.Contains(telemetry.Stopped, static span => span.OperationName == "ssh.session.start" && span.Status == ActivityStatusCode.Error);

		string[] messages = [.. log.Entries.Select(static entry => entry.Message)];

		foreach (string failure in (string[])["authorization policy failed", "session program failed", "subsystem failed", "failed after its request was answered"])
		{
			Assert.Contains(messages, text => text.Contains(failure, StringComparison.Ordinal)
				&& text.Contains("System.InvalidOperationException", StringComparison.Ordinal));
		}

		// The user's name is logged once it has authenticated, masked, and nowhere else.
		Assert.Contains(messages, static text => text.Contains("*********er authenticated with password", StringComparison.Ordinal));
		string[] traced = [.. telemetry.Activities, .. telemetry.Measurements];
		Assert.DoesNotContain(traced, static text => text.Contains("canary", StringComparison.Ordinal));

		// The one text of a client in a log is what the transport reports of its farewell, escaped.
		Assert.All(
			log.Entries.Select(static entry => entry.Everything).Where(static text => !text.Contains("canary-goodbye", StringComparison.Ordinal)),
			static text => Assert.DoesNotContain("canary-", text, StringComparison.Ordinal));
		Assert.All(log.Entries, static entry => Assert.Empty(entry.Exception));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-004")]
	public async Task MadeUpMethod_IsCountedAsOther()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		await client.AuthenticateAsync(ClientPeer.USER, "made-up-method@example.com", [], Token);
		await client.AuthenticateAsync(ClientPeer.USER, "none", [], Token);

		Assert.Contains(ATTEMPTS + "other ssh.auth.result=failure", telemetry.Measurements);
		Assert.Contains(ATTEMPTS + "none ssh.auth.result=failure", telemetry.Measurements);
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-004")]
	public async Task ChannelOfAnotherType_IsCountedAsOther_WithHowItsOpenEnded()
	{
		using TelemetryRecorder telemetry = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, configure: static builder =>
		{
			foreach (string type in (string[])[OwnChannels.ACCEPTING, OwnChannels.IGNORING, OwnChannels.FAILING])
			{
				builder.Services.AddSingleton<ISshChannelHandler>(new OwnChannels(type));
			}
		});
		await using ClientPeer client = await ClientPeer.LoginAsync(host.Listener.Connect(), Token);

		await using ISshChannel channel = await client.Connection.OpenChannelAsync(OwnChannels.ACCEPTING, cancellationToken: Token);
		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await client.Connection.OpenChannelAsync(OwnChannels.IGNORING, cancellationToken: Token));
		await Assert.ThrowsAsync<SshChannelOpenException>(async () => await client.Connection.OpenChannelAsync(OwnChannels.FAILING, cancellationToken: Token));

		const string OPENED = "ssh.server.channels ssh.channel.type=other";
		await Waiting.UntilAsync(() => telemetry.Measurements.Count(static text => text.StartsWith(OPENED, StringComparison.Ordinal)) == 3, Token);
		Assert.Contains(OPENED, telemetry.Measurements);
		Assert.Contains(OPENED + " error.type=refused", telemetry.Measurements);
		Assert.Contains(OPENED + " error.type=System.InvalidOperationException", telemetry.Measurements);
		Assert.DoesNotContain(telemetry.Activities, static text => text.Contains("tests.invalid", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-SRVTEL-005")]
	public async Task LongUserName_IsCutInTheLog()
	{
		using RecordingLoggerFactory log = new();
		await using ServerHost host = await ServerHost.StartAsync(Token, log: log);
		await using ClientPeer client = await ClientPeer.HandshakeAsync(host.Listener.Connect(), Token);

		Assert.True(await client.TryPasswordAsync(new string('u', 200), ServerHost.PASSWORD, Token));

		await Waiting.UntilAsync(() => log.Entries.Any(static entry => entry.Message.Contains(" authenticated with ", StringComparison.Ordinal)), Token);
		// 64 characters and the three dots are cut to, of which the mask leaves the last four.
		Assert.Contains(log.Entries, static entry => entry.Message.Contains(": " + new string('*', 63) + "u... authenticated with password", StringComparison.Ordinal));
	}

	private static IEnumerable<double> Values(TelemetryRecorder telemetry, string instrument) =>
		telemetry.Values.Where(measured => measured.Instrument == instrument).Select(static measured => measured.Value);

	private sealed class FaultyAddressPolicy : ISshAddressPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(EndPoint? remoteEndPoint, CancellationToken cancellationToken = default) =>
			throw new InvalidOperationException("canary-address-fault");
	}

	// Accepts its channel, leaves it unanswered or fails, by its type.
	private sealed class OwnChannels(string type) : ISshChannelHandler
	{
		public const string ACCEPTING = "accepting@tests.invalid";
		public const string IGNORING = "ignoring@tests.invalid";
		public const string FAILING = "failing@tests.invalid";

		public string ChannelType => type;

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			if (type == FAILING)
			{
				throw new InvalidOperationException("canary-channel-fault");
			}

			if (type == ACCEPTING)
			{
				await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
				await channel.Closed.ConfigureAwait(false);
			}
		}
	}

	private sealed class FaultyPolicy : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			request.Target == "canary-command-refused-by-policy"
				? throw new InvalidOperationException("canary-policy-fault")
				: ValueTask.FromResult(SshAuthorizationDecision.Abstain);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server disposes the program it is given.")]
	private sealed class FaultyCommands : ISshCommandHandler
	{
		public ValueTask<ISshSessionProgram> StartAsync(ISshServerSession session, string command, CancellationToken cancellationToken = default) =>
			command == "canary-command-that-cannot-start"
				? throw new InvalidOperationException("canary-start-fault")
				: ValueTask.FromResult<ISshSessionProgram>(new FaultyProgram());
	}

	private sealed class FaultyProgram : ISshSessionProgram
	{
		public Task<SshSessionExit> Completion { get; } = FailAsync();

		public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

		public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private static async Task<SshSessionExit> FailAsync()
		{
			await Task.Yield();

			throw new InvalidOperationException("canary-program-fault");
		}
	}

	private sealed class AcceptingSubsystem : ISshSubsystem
	{
		public string Name => "accepting";

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	private sealed class FaultyReplyHandler : ISshChannelRequestReplyHandler
	{
		public const string NAME = "faulty@tests.invalid";

		public string ChannelType => SshChannelTypes.SESSION;

		public string RequestName => NAME;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(true);

		public void Replied(ISshChannel channel, SshRequest request, bool succeeded) =>
			throw new InvalidOperationException("canary-reply-fault");
	}

	private sealed class FaultySubsystem : ISshSubsystem
	{
		public string Name => "faulty";

		public async ValueTask RunAsync(ISshSubsystemRequest request, CancellationToken cancellationToken = default)
		{
			await Task.Yield();

			throw new InvalidOperationException("canary-subsystem-fault");
		}
	}
}
