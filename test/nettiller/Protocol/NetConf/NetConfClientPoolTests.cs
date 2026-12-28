// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of which session a one-shot call gets: an idle one of the same credential, and never one that is broken or was held.</summary>
public sealed class NetConfClientPoolTests
{
	private static readonly DeviceCredentials _credentials = new("netops") { ClientCertificatePem = "certificate", ClientCertificateKeyPem = "key" };

	private static readonly DeviceTarget _target = new("device.invalid") { DeviceType = "generic", Credentials = _credentials };

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static ServiceProvider Provider(NetConfLoopbackConnector connector, Action<NetConfOptions>? configure = null)
	{
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(connector);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol(configure);
		return services.BuildServiceProvider();
	}

	private static NetConfLoopbackConnector Connector()
	{
		NetConfLoopbackConnector connector = new();
		connector.Server.Datastores.Load("running", "<system xmlns=\"urn:example\"><name>r1</name></system>");
		return connector;
	}

	private static int Sent(NetConfLoopbackConnector connector, string text) => connector.Server.Log.Count(entry => entry.FromClient && entry.Text.Contains(text, StringComparison.Ordinal));

	/// <summary>Calls with one credential share a session; another credential never gets it.</summary>
	[Fact]
	public async Task ASession_IsReusedForItsCredentialOnly()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		_ = await client.GetAsync(_target, cancellationToken: Token);
		_ = await client.GetAsync(_target, cancellationToken: Token);
		Assert.Equal(1, connector.Server.ConnectionsOpened);

		_ = await client.GetAsync(_target with { Credentials = new("other") { ClientCertificatePem = "c2", ClientCertificateKeyPem = "k2" } }, cancellationToken: Token);
		Assert.Equal(2, connector.Server.ConnectionsOpened);
	}

	/// <summary><c>SessionIdleTimeout</c> of the domain, not the idle time of the pool options, says how long a session waits for the next call.</summary>
	/// <param name="idle">The option in seconds.</param>
	/// <param name="pause">The pause between the calls in seconds.</param>
	/// <param name="connections">The connections for the two calls.</param>
	[Theory]
	[InlineData(600, 300, 1)]
	[InlineData(5, 10, 2)]
	public async Task SessionIdleTimeout_SaysHowLongASessionWaits(int idle, int pause, int connections)
	{
		ManualTimeProvider time = new();
		await using NetConfLoopbackConnector connector = Connector();
		ServiceCollection services = new();
		_ = services.AddSingleton<TimeProvider>(time).AddSingleton<INetConfConnector>(connector);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol(options => options.SessionIdleTimeout = TimeSpan.FromSeconds(idle));
		await using ServiceProvider provider = services.BuildServiceProvider();
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		_ = await client.GetAsync(_target, cancellationToken: Token);
		time.Advance(TimeSpan.FromSeconds(pause));
		_ = await client.GetAsync(_target, cancellationToken: Token);

		Assert.Equal(connections, connector.Server.ConnectionsOpened);
	}

	/// <summary>A session that a call broke is closed.</summary>
	[Fact]
	public async Task ABrokenSession_IsNotReused()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		connector.Server.Inject(NetConfServerFault.WrongMessageId);

		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => client.GetAsync(_target, cancellationToken: Token));
		_ = await client.GetAsync(_target, cancellationToken: Token);

		Assert.Equal(2, connector.Server.ConnectionsOpened);
	}

	/// <summary>A held session, which may hold a lock, is closed with its disposal and never handed to a later call.</summary>
	[Fact]
	public async Task AHeldSession_IsNeverPooled()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		await using (INetConfSession session = await client.OpenAsync(_target, Token))
		{
			_ = await session.GetAsync(cancellationToken: Token);
		}

		_ = await client.GetAsync(_target, cancellationToken: Token);

		Assert.Equal(2, connector.Server.ConnectionsOpened);
		Assert.Equal(1, Sent(connector, "close-session"));
	}

	/// <summary>An idle session gives up the only slot for a call that opens a session of its own.</summary>
	[Fact]
	public async Task AnIdleSession_MakesRoom()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();
		_ = await client.GetAsync(_target, cancellationToken: Token);

		await using INetConfSession session = await client.OpenAsync(_target, Token);

		Assert.Equal(2, connector.Server.ConnectionsOpened);
		Assert.Equal(1, Sent(connector, "close-session"));
	}
}
