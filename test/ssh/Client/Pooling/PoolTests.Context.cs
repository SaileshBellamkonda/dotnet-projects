// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Net;

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Pooling;

/// <summary>Whose ambient values a connect of a pool sees: a provider of credentials can read them.</summary>
public sealed partial class PoolTests
{
	private static readonly AsyncLocal<string?> _caller = new();

	// The release of one caller makes the room that another one's connect takes.
	[Fact]
	[Trait("Case", "TC-CLIENT-010")]
	public async Task ConnectStartedByAnothersRelease_RunsInTheContextOfTheCallerItIsFor()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, TwoBusyAtMost);
		ContextRecorder connector = new(server.Server.Connector);
		SshConnectionIdentity identity = PoolClient.Identity() with { CarrierConnector = connector };
		ISshConnectionLease held = await client.Pool.RentAsync(PoolClient.Identity(), Token);
		await client.Pool.RentAsync(PoolClient.Identity(), Token);
		Task<ISshConnectionLease> waiting = RentAs("second", client, identity);
		_caller.Value = "first";

		await held.DisposeAsync();

		await waiting.WaitAsync(Token);
		Assert.Equal(["second"], connector.Seen);
	}

	// No caller asks for it, so it runs with no ambient value at all.
	[Fact]
	[Trait("Case", "TC-CLIENT-022")]
	public async Task RestoringConnect_RunsInNoCallersContext()
	{
		await using ServingServer server = new();
		await using TestClient client = PoolClient.Create(server, static builder => builder
			.UseReconnectPolicy(TestClient.OWNER, new RecordingReconnectPolicy(TimeSpan.Zero))
			.UpdateReconnectOptions(TestClient.OWNER, static options => options.Enabled = true));
		ContextRecorder connector = new(server.Server.Connector);
		SshConnectionIdentity identity = PoolClient.Identity() with { CarrierConnector = connector };
		await (await RentAs("first", client, identity)).DisposeAsync();
		SshConnection served = await server.ConnectionAsync(0, Token);

		await served.DisposeAsync();

		await server.ConnectionAsync(1, Token);
		Assert.Equal(["first", null], connector.Seen);
	}

	private async Task<ISshConnectionLease> RentAs(string caller, TestClient client, SshConnectionIdentity identity)
	{
		_caller.Value = caller;

		return await client.Pool.RentAsync(identity, Token);
	}

	private sealed class ContextRecorder(ISshCarrierConnector inner) : ISshCarrierConnector
	{
		public ConcurrentQueue<string?> Seen { get; } = new();

		public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
		{
			Seen.Enqueue(_caller.Value);

			return inner.ConnectAsync(target, cancellationToken);
		}
	}
}
