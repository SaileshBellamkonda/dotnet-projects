// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Client.Doubles;
using GoldBull.Ssh.Protocol.Authentication;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>What the client reports of itself, and what it never reports.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelemetryTests : IDisposable
{
	private const string COMMAND = "canary-command-5121";
	private const string OUTPUT = "canary-output-8807";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public TelemetryTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CLIENT-035")]
	public async Task ConnectAndCommand_AreTraced_AndMeasured()
	{
		using TelemetryRecorder telemetry = new();
		await using ServingServer server = new(Writing().Configure);
		await using TestClient client = PoolClient.Create(server);

		await RunCommandAsync(client, PoolClient.Identity());

		AssertReported(telemetry.Activities, "ssh.connect ", "network.protocol.name=ssh", "network.protocol.version=2.0");
		AssertReported(telemetry.Activities, "ssh.authenticate ", "ssh.auth.method=password");
		AssertReported(telemetry.Activities, "ssh.channel.open ", "ssh.channel.type=session");
		AssertReported(telemetry.Activities, "ssh.session.start ", "ssh.session.request=exec");
		AssertReported(telemetry.Measurements, "ssh.client.connect.duration ");
		AssertReported(telemetry.Measurements, "ssh.client.authentication.duration ", "ssh.auth.method=password");
		AssertReported(telemetry.Measurements, "ssh.client.connections ");
		AssertReported(telemetry.Measurements, "ssh.client.channels ", "ssh.channel.type=session");
		AssertReported(telemetry.Measurements, "ssh.client.sessions ", "ssh.session.request=exec");

		// A registered connector does not say what it uses.
		Assert.DoesNotContain(telemetry.Activities, static text => text.Contains("network.transport", StringComparison.Ordinal));
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-035")]
	public async Task ConnectOverTheBuiltInCarrier_NamesItsTransport()
	{
		using TelemetryRecorder telemetry = new();
		using TcpListener listener = new(IPAddress.Loopback, 0);
		listener.Start();
		int port = ((IPEndPoint)listener.LocalEndpoint).Port;
		listener.Stop();
		ServiceCollection services = new();
		services.AddSshClient();
		await using ServiceProvider provider = services.BuildServiceProvider();

		await Assert.ThrowsAsync<SshCarrierException>(
			() => provider.GetRequiredService<ISshClient>().ConnectAsync(TestClient.Identity("127.0.0.1", port), Token).AsTask());

		AssertReported(telemetry.Activities, "ssh.connect ", "network.transport=tcp");
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-035")]
	public async Task ConnectOverATcpConnectorTheCallerRegisters_NamesItsTransport()
	{
		using TelemetryRecorder telemetry = new();
		using Socket taken = new(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
		taken.Bind(new IPEndPoint(IPAddress.Loopback, 0));
		ServiceCollection services = new();
		services.AddSingleton<ISshCarrierConnector>(new SshTcpCarrierConnector());
		services.AddSshClient();
		await using ServiceProvider provider = services.BuildServiceProvider();

		await Assert.ThrowsAsync<SshCarrierException>(
			() => provider.GetRequiredService<ISshClient>()
				.ConnectAsync(TestClient.Identity("127.0.0.1", ((IPEndPoint)taken.LocalEndPoint!).Port), Token)
				.AsTask());

		AssertReported(telemetry.Activities, "ssh.connect ", "network.transport=tcp");
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-036")]
	public async Task Secrets_AreInNoLogActivityOrMetric()
	{
		const string WRONG_PASSWORD = "canary-password-3319";
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		await using ServingServer server = new(Writing().Configure);
		await using TestClient client = PoolClient.Create(server, log: log);
		SshConnectionIdentity wrong = PoolClient.Identity() with { Credentials = new SshCredentialSet { Methods = [new PasswordMethod(WRONG_PASSWORD)] } };

		SshAuthenticationException failure = await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(wrong, Token));
		await RunCommandAsync(client, PoolClient.Identity());

		string[] reported = [.. log.Entries.Select(static entry => entry.Message), .. telemetry.Activities, .. telemetry.Measurements, failure.ToString()];
		string refused = $"error.type={typeof(SshAuthenticationException).FullName}";
		AssertReported(telemetry.Activities, "ssh.connect ", refused);
		AssertReported(telemetry.Activities, "ssh.authenticate ", refused);
		AssertReported(telemetry.Measurements, "ssh.client.connect.duration ", refused);
		AssertReported(telemetry.Measurements, "ssh.client.authentication.duration ", refused);
		Assert.Contains(log.Entries, static entry => entry.Message.Contains(nameof(SshAuthenticationException), StringComparison.Ordinal));

		foreach (string secret in new[] { WRONG_PASSWORD, TestServer.PASSWORD, COMMAND, OUTPUT })
		{
			Assert.DoesNotContain(reported, text => text.Contains(secret, StringComparison.Ordinal));
		}
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-037")]
	public async Task HostUserAndCommand_AreInNoMetricTag()
	{
		const string HOST = "canary-host-7745.example";
		const string USER = "canary-user-2290";
		const string CHANNEL_TYPE = "canary-channel@contoso.example";
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		await using ServingServer server = new(Writing().Configure);
		await using TestClient client = PoolClient.Create(server, log: log);
		SshConnectionIdentity identity = PoolClient.Identity(HOST, USER);

		await RunCommandAsync(client, identity);

		await using (ISshConnection connection = await client.ConnectAsync(identity, Token))
		{
			await Assert.ThrowsAsync<SshChannelOpenException>(() => connection.OpenChannelAsync(CHANNEL_TYPE, options: null, Token).AsTask());
		}

		// What an error says can name the server, so only its type is reported.
		SshConnectionIdentity unreachable = identity with { CarrierConnector = new FailingConnector($"No way to {HOST} for {USER}.") };
		await Assert.ThrowsAsync<SshCarrierException>(() => client.ConnectAsync(unreachable, Token));

		AssertReported(telemetry.Measurements, "ssh.client.channels ", "ssh.channel.type=other");
		AssertReported(telemetry.Activities, "ssh.connect ", $"error.type={typeof(SshCarrierException).FullName}");

		// Neither does a span or a log carry them: the specification asks it of metric tags, and the client goes further.
		string[] reported = [.. log.Entries.Select(static entry => entry.Message), .. telemetry.Activities, .. telemetry.Measurements];

		foreach (string value in new[] { HOST, USER, COMMAND, CHANNEL_TYPE })
		{
			Assert.DoesNotContain(reported, text => text.Contains(value, StringComparison.Ordinal));
		}
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-036")]
	public async Task TextTheServerChose_IsInNoSpanOrMetric_AndInNoLogAboveDebug()
	{
		const string BANNER = "canary-banner-6042";
		const string METHOD = "canary-method@contoso.example";
		const string SIGNAL_MESSAGE = "canary-signal-9913";
		const string DISCONNECT = "canary-disconnect-2278";
		using TelemetryRecorder telemetry = new();
		using RecordingLoggerFactory log = new();
		ProgramDouble program = new();
		await using ServingServer server = new(program.Configure);
		server.Answer = request =>
		{
			IReadOnlyList<SshMessage> answer = TestServer.AnswerPassword(request);

			return answer[0].Number == AuthenticationWire.SUCCESS_NUMBER
				? answer
				: [SshAuthenticationMessages.Banner(BANNER), SshAuthenticationMessages.Failure(["password", METHOD], partialSuccess: false)];
		};
		await using TestClient client = PoolClient.Create(server, log: log);
		SshConnectionIdentity wrong = PoolClient.Identity() with { Credentials = new SshCredentialSet { Methods = [new PasswordMethod("wrong")] } };
		await Assert.ThrowsAsync<SshAuthenticationException>(() => client.ConnectAsync(wrong, Token));

		await using ISshConnection connection = await client.ConnectAsync(PoolClient.Identity(), Token);
		SshConnection served = await server.ConnectionAsync(0, Token);
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		ISshChannel peer = await program.NextChannelAsync(Token);
		await using ISshRemoteProgram running = await new SshSessionClient().StartCommandAsync(channel, COMMAND, cancellationToken: Token);
		await SessionFixture.ExitWithSignalAsync(peer, SshSignalNames.TERMINATE, coreDumped: false, SIGNAL_MESSAGE, Token);
		await peer.DisposeAsync();
		await running.Completion.WaitAsync(Token);
		await served.DisconnectAsync(SshDisconnectReason.ByApplication, DISCONNECT, Token);
		await connection.Closed.WaitAsync(Token);

		// The log has it, for whoever asks for that much.
		while (!log.Entries.Any(static entry => entry.Message.Contains(DISCONNECT, StringComparison.Ordinal)))
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}

		string[] reported =
		[
			.. log.Entries.Where(static entry => entry.Level > LogLevel.Debug).Select(static entry => entry.Message),
			.. telemetry.Activities,
			.. telemetry.Measurements,
		];

		foreach (string text in new[] { BANNER, METHOD, SIGNAL_MESSAGE, DISCONNECT })
		{
			Assert.DoesNotContain(reported, entry => entry.Contains(text, StringComparison.Ordinal));
		}
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	[Trait("Case", "TC-CLIENT-037")]
	public async Task SpanOfAReconnect_HasNoParent_AndNamesNobody(bool refused)
	{
		const string HOST = "canary-host-3301.example";
		const string USER = "canary-user-8812";
		using TelemetryRecorder telemetry = new();
		await using ServingServer server = new(Writing().Configure);
		await using TestClient client = PoolClient.Create(server, static builder => builder
			.UpdateReconnectOptions(TestClient.OWNER, static options =>
			{
				options.Enabled = true;
				options.FirstDelay = TimeSpan.FromMilliseconds(1);
				options.MaximumDelay = TimeSpan.FromMilliseconds(1);
			}));
		SpanRecorder connector = new(server.Server.Connector);
		SshConnectionIdentity identity = PoolClient.Identity(HOST, USER) with { CarrierConnector = connector };
		await (await client.Pool.RentAsync(identity, Token)).DisposeAsync();
		SshConnection served = await server.ConnectionAsync(0, Token);

		if (refused)
		{
			server.Answer = static _ => [SshAuthenticationMessages.Failure(["password"], partialSuccess: false)];
		}

		await served.DisposeAsync();

		while (connector.Spans.Count < 2 || !connector.Spans.Last().IsStopped)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}

		Activity span = connector.Spans.Last();
		Assert.Equal("ssh.connect", span.OperationName);
		Assert.Null(span.ParentId);
		Assert.Equal(refused ? typeof(SshAuthenticationException).FullName : null, span.GetTagItem("error.type"));
		Assert.DoesNotContain(span.TagObjects, static tag => $"{tag.Value}".Contains("canary", StringComparison.Ordinal));
		Assert.Null(span.StatusDescription);
	}

	public void Dispose() => _timeout.Dispose();

	private static void AssertReported(IEnumerable<string> reported, string name, params string[] tags) =>
		Assert.Contains(
			reported,
			text => text.StartsWith(name, StringComparison.Ordinal) && tags.All(tag => text.Contains(tag, StringComparison.Ordinal)));

	private static ProgramDouble Writing() => new()
	{
		BeforeAnswer = static async (server, _, token) =>
		{
			await server.Stream.WriteAsync(Encoding.UTF8.GetBytes(OUTPUT), token);
			await server.Stream.FlushAsync(token);
		},
	};

	private async Task RunCommandAsync(TestClient client, SshConnectionIdentity identity)
	{
		SshSessionClient sessions = new();
		await using ISshConnection connection = await client.ConnectAsync(identity, Token);
		ISshChannel channel = await connection.OpenChannelAsync(SshChannelTypes.SESSION, options: null, Token);
		await using ISshRemoteProgram program = await sessions.StartCommandAsync(channel, COMMAND, cancellationToken: Token);
		await SessionFixture.ReadTextAsync(program.Channel.Stream, OUTPUT, Token);
	}

	// The span of a connect is the current one where its carrier is opened.
	private sealed class SpanRecorder(ISshCarrierConnector inner) : ISshCarrierConnector
	{
		public ConcurrentQueue<Activity> Spans { get; } = new();

		public ValueTask<ISshCarrier> ConnectAsync(EndPoint endPoint, CancellationToken cancellationToken = default)
		{
			if (Activity.Current is Activity span)
			{
				Spans.Enqueue(span);
			}

			return inner.ConnectAsync(endPoint, cancellationToken);
		}
	}

	private sealed class FailingConnector(string message) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint endPoint, CancellationToken cancellationToken = default) =>
			ValueTask.FromException<ISshCarrier>(new SshCarrierException(message));
	}
}
