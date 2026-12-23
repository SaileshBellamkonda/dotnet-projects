// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Server.Doubles;

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Serving a carrier that did not come from the listener, as a server that calls home does (RFC 8071 section 1.4).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the test's peers the other.")]
public sealed class CarrierServerTests : IDisposable
{
	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public CarrierServerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(20));

	private CancellationToken Token => _timeout.Token;

	[Fact]
	[Trait("Case", "TC-CALLHOME-001")]
	public async Task GivenCarrier_IsServed_AndItsConnectionReturnedAndListed()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		(InMemoryCarrier client, InMemoryCarrier given) = InMemoryCarrier.CreatePair();
		Task<ClientPeer> loggingIn = ClientPeer.LoginAsync(client, Token);

		ISshConnection connection = await host.CarrierServer.ServeAsync(given, Token);

		await using ClientPeer peer = await loggingIn;
		Assert.True(connection.IsServer);
		Assert.Equal(ClientPeer.USER, connection.UserName);
		Assert.Equal(ClientPeer.USER, Assert.Single(host.Connections.List()).User?.UserName);
		await connection.DisposeAsync();
		await peer.Connection.Closed.WaitAsync(Token);

		while (host.Connections.List().Count > 0)
		{
			await Task.Delay(10, Token);
		}
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-010")]
	public async Task CancelBeforeAuthentication_EndsTheConnection()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		(InMemoryCarrier client, InMemoryCarrier given) = InMemoryCarrier.CreatePair();
		using CancellationTokenSource gaveUp = CancellationTokenSource.CreateLinkedTokenSource(Token);
		Task<ISshConnection> serving = host.CarrierServer.ServeAsync(given, gaveUp.Token).AsTask();
		await using ClientPeer peer = await ClientPeer.HandshakeAsync(client, Token);

		await gaveUp.CancelAsync();

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => serving);
		await Assert.ThrowsAsync<SshDisconnectedException>(async () => await peer.Transport.ReceiveAsync(Token));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-011")]
	public async Task ClientThatLeavesWithoutAuthenticating_FailsTheCall()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		(InMemoryCarrier client, InMemoryCarrier given) = InMemoryCarrier.CreatePair();
		Task<ISshConnection> serving = host.CarrierServer.ServeAsync(given, Token).AsTask();
		ClientPeer peer = await ClientPeer.HandshakeAsync(client, Token);

		await peer.DisposeAsync();

		await Assert.ThrowsAnyAsync<SshException>(() => serving);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-012")]
	public async Task CarrierBeyondTheUnauthenticatedLimit_IsRefused()
	{
		await using ServerHost host = await ServerHost.StartAsync(
			Token,
			builder => builder.UpdateDefenceOptions(ServerHost.OWNER, static defence => defence.MaximumUnauthenticatedConnections = 1));
		(InMemoryCarrier firstClient, InMemoryCarrier first) = InMemoryCarrier.CreatePair();
		(InMemoryCarrier secondClient, InMemoryCarrier second) = InMemoryCarrier.CreatePair();
		Task<ISshConnection> pending = host.CarrierServer.ServeAsync(first, Token).AsTask();
		await using ClientPeer waiting = await ClientPeer.HandshakeAsync(firstClient, Token);

		SshDisconnectedException refused = await Assert.ThrowsAsync<SshDisconnectedException>(() => host.CarrierServer.ServeAsync(second, Token).AsTask());

		Assert.Equal(SshDisconnectReason.TooManyConnections, refused.DisconnectReason);
		Assert.False(pending.IsCompleted);
		await secondClient.DisposeAsync();
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-021")]
	public async Task StoppedServer_EndsWhatItServes_AndTakesNoMore()
	{
		await using ServerHost host = await ServerHost.StartAsync(Token);
		(InMemoryCarrier client, InMemoryCarrier given) = InMemoryCarrier.CreatePair();
		Task<ClientPeer> loggingIn = ClientPeer.LoginAsync(client, Token);
		ISshConnection connection = await host.CarrierServer.ServeAsync(given, Token);
		await using ClientPeer peer = await loggingIn;

		await host.StopServicesAsync(new CancellationToken(canceled: true));

		await connection.Closed.WaitAsync(Token);
		(InMemoryCarrier late, InMemoryCarrier refused) = InMemoryCarrier.CreatePair();
		await Assert.ThrowsAsync<InvalidOperationException>(() => host.CarrierServer.ServeAsync(refused, Token).AsTask());
		Assert.Equal(0, await late.Stream.ReadAsync(new byte[1], Token));
	}

	public void Dispose() => _timeout.Dispose();
}
