// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>What the client reports of itself, and what it never reports.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[Trait("Category", "Pending")]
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

		Assert.NotEmpty(telemetry.Activities);
		Assert.NotEmpty(telemetry.Measurements);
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
		Assert.NotEmpty(log.Entries);
		Assert.NotEmpty(telemetry.Activities);
		Assert.NotEmpty(telemetry.Measurements);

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
		using TelemetryRecorder telemetry = new();
		await using ServingServer server = new(Writing().Configure);
		await using TestClient client = PoolClient.Create(server);

		await RunCommandAsync(client, PoolClient.Identity(HOST, USER));

		Assert.NotEmpty(telemetry.Measurements);

		foreach (string value in new[] { HOST, USER, COMMAND })
		{
			Assert.DoesNotContain(telemetry.Measurements, text => text.Contains(value, StringComparison.Ordinal));
		}
	}

	public void Dispose() => _timeout.Dispose();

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
}
