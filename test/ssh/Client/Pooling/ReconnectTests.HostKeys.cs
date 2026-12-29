// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4251 sections 4.1 and 9.3.4.

using GoldBull.Ssh.Client.Doubles;

namespace GoldBull.Ssh.Client.Pooling;

// A policy that accepts unknown keys and keeps nothing must not let a lost connection come back with another key.
public sealed partial class ReconnectTests
{
	[Fact]
	[Trait("Case", "TC-CLIENT-024")]
	public async Task ChangedKey_IsNotPutToAnAcceptingPolicy()
	{
		RecordingReconnectPolicy delays = new(TimeSpan.Zero);
		AcceptingUnknownKeys unknown = new();
		await using ServingServer server = new();
		await using ServingServer replaced = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(delays));
		SshConnectionIdentity identity = Accepting(unknown);
		await RentAndReturnAsync(client, identity);
		SshConnection served = await server.ConnectionAsync(0, Token);

		server.Connector.Target = replaced.Server.Connector;
		await served.DisposeAsync();
		await server.Connector.WaitForAttemptsAsync(2, Token);
		await Task.Delay(_quiet, Token);

		Assert.Equal(2, server.Connector.Attempts);

		// The refusal stands for the connects that follow too.
		SshHostKeyChangedException failure = await Assert.ThrowsAsync<SshHostKeyChangedException>(() => client.Pool.RentAsync(identity, Token).AsTask());
		await Assert.ThrowsAsync<SshHostKeyChangedException>(() => client.Pool.RentAsync(identity, Token).AsTask());

		Assert.Equal(SshFingerprint.Sha256(server.Server.HostKey.Blob.Span), failure.KnownFingerprint);
		Assert.Equal(1, unknown.Calls);
		Assert.Empty(replaced.Server.AuthenticationRequests);

		// The server that was known is taken back.
		server.Connector.Target = server.Server.Connector;
		await RentAndReturnAsync(client, identity);
	}

	[Fact]
	[Trait("Case", "TC-CLIENT-024")]
	public async Task RentWhileReconnectWaits_IsHeldToTheLostKey()
	{
		AcceptingUnknownKeys unknown = new();
		await using ServingServer server = new();
		await using ServingServer replaced = new();
		await using TestClient client = PoolClient.Create(server, Reconnecting(new RecordingReconnectPolicy(TimeSpan.FromHours(1))));
		SshConnectionIdentity identity = Accepting(unknown);
		ISshConnectionLease lease = await client.Pool.RentAsync(identity, Token);
		ISshConnection lost = lease.Connection;
		await lease.DisposeAsync();
		SshConnection served = await server.ConnectionAsync(0, Token);

		server.Connector.Target = replaced.Server.Connector;
		await served.DisposeAsync();
		await lost.Closed.WaitAsync(Token);

		await Assert.ThrowsAsync<SshHostKeyChangedException>(() => client.Pool.RentAsync(identity, Token).AsTask());
		Assert.Equal(1, unknown.Calls);
		Assert.Empty(replaced.Server.AuthenticationRequests);
	}

	private static SshConnectionIdentity Accepting(AcceptingUnknownKeys unknown) => PoolClient.Identity() with
	{
		HostTrust = new SshHostTrust { Verifier = new SshKnownHostVerifier(new MemoryKnownHostStore()), UnknownKeys = unknown },
	};
}
