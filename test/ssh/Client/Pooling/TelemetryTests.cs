// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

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

	private sealed class FailingConnector(string message) : ISshCarrierConnector
	{
		public ValueTask<ISshCarrier> ConnectAsync(EndPoint endPoint, CancellationToken cancellationToken = default) =>
			ValueTask.FromException<ISshCarrier>(new SshCarrierException(message));
	}
}
