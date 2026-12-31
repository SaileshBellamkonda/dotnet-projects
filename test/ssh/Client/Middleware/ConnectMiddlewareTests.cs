// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using GoldBull.Ssh.Client.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Client.Middleware;

/// <summary>The connect middleware of a client is asked once for each real connection, before the carrier is opened.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConnectMiddlewareTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
	private readonly Probe<SshConnectMiddlewareContext> _probe = new();
	private readonly AuditLog _audit = new();

	public ConnectMiddlewareTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCLI-001")]
	public async Task RunsOnceForAConnection_BeforeTheCarrier()
	{
		await using ServingServer server = new(new ProgramDouble().Configure);
		await using TestClient client = Client(server);
		int attempts = -1;
		_probe.Behaviour = (context, next, cancellationToken) =>
		{
			attempts = server.Connector.Attempts;

			return next(context, cancellationToken);
		};

		await using ISshConnection connection = await ConnectAsync(client, Token);
		await using ISshChannel first = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);
		await using ISshChannel second = await connection.OpenChannelAsync(SshChannelTypes.SESSION, cancellationToken: Token);

		SshConnectMiddlewareContext asked = Assert.Single(_probe.Calls);
		Assert.Equal((0, false, (string?)null), (asked.Hop, asked.CallHome, asked.ClientName));
		Assert.Equal((TestServer.HOST, 22, TestServer.USER), (asked.Identity!.HostName, asked.Identity.Port, asked.Identity.UserName));
		Assert.Equal(0, attempts);
	}

	[Theory]
	[Trait("Case", "TC-MWCLI-002")]
	[InlineData(false)]
	[InlineData(true)]
	public async Task RefusedConnect_OpensNoCarrierAndRecordsADenial(bool throws)
	{
		await using ServingServer server = new();
		await using TestClient client = Client(server);
		if (throws)
		{
			_probe.Behaviour = static (_, _, _) => throw new InvalidOperationException("No.");
		}
		else
		{
			_probe.Refuse();
		}

		SshClientMiddlewareRefusedException refused =
			await Assert.ThrowsAsync<SshClientMiddlewareRefusedException>(() => ConnectAsync(client, Token));

		Assert.EndsWith("gate", refused.Middleware, StringComparison.Ordinal);
		Assert.Equal(0, server.Connector.Attempts);
		SshAuditEvent denied = Assert.Single(_audit.Of(SshAuditEventTypes.CONNECTION));
		Assert.Equal(SshAuditOutcome.Denied, denied.Outcome);
		Assert.Equal(refused.Middleware, denied.Properties["middleware"]);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-003")]
	public async Task FailingLocalLookup_IsNotAskedAbout()
	{
		await using ServingServer server = new();
		await using TestClient client = new(
			server.Connector,
			builder => builder.AddMiddleware(TestClient.OWNER, "gate", _probe),
			services => services.AddSingleton<ISshChannelHandler>(static _ => throw new InvalidOperationException("Not registered.")));

		InvalidOperationException failure = await Assert.ThrowsAsync<InvalidOperationException>(() => ConnectAsync(client, Token));

		Assert.Equal("Not registered.", failure.Message);
		Assert.Empty(_probe.Calls);
		Assert.Equal(0, server.Connector.Attempts);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-004")]
	public async Task TimeTheMiddlewareTakes_IsNoPartOfTheHandshakeLimit()
	{
		ManualTimeProvider clock = new();
		await using ServingServer server = new();
		await using TestClient client = new(
			server.Connector,
			Configure(server),
			services => services.AddSingleton<TimeProvider>(clock));
		_probe.Behaviour = (context, next, cancellationToken) =>
		{
			clock.Advance(TimeSpan.FromMinutes(5));

			return next(context, cancellationToken);
		};

		await using ISshConnection connection = await ConnectAsync(client, Token);

		Assert.False(connection.Closed.IsCompleted);
	}

	[Fact]
	[Trait("Case", "TC-MWCLI-005")]
	public async Task CallerThatGivesUp_EndsAWaitingMiddleware()
	{
		await using ServingServer server = new();
		await using TestClient client = Client(server);
		TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		_probe.Behaviour = async (_, _, _) =>
		{
			waiting.SetResult();
			await release.Task;
		};
		using CancellationTokenSource caller = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnection> connecting = client.ConnectAsync(TestClient.Identity(), caller.Token);
		await waiting.Task.WaitAsync(Token);

		await caller.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => connecting);
		Assert.Equal(0, server.Connector.Attempts);
		release.SetResult();
	}

	private Action<ISshClientBuilder> Configure(ServingServer server) => builder =>
	{
		builder.ConfigureAuthentication(authentication =>
			authentication.UseKnownHostStore(TestClient.OWNER, new MemoryKnownHostStore(server.Server.Entry())));
		builder.ConfigureGovernance(governance => governance.AddAuditSink(TestClient.OWNER, "test", _audit));
		builder.AddMiddleware(TestClient.OWNER, "gate", _probe);
	};

	private TestClient Client(ServingServer server) => new(server.Connector, Configure(server));

	private static async Task<ISshConnection> ConnectAsync(TestClient client, CancellationToken cancellationToken = default) => await client.ConnectAsync(TestClient.Identity(), cancellationToken);
}
