// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the one-shot reads, the probe and the held session of the client, against the loopback server.</summary>
public sealed class NetConfClientReadTests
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

	/// <summary>The reads through the runner.</summary>
	[Fact]
	public async Task TheReads_ReturnTheData()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		NetConfResult all = await client.GetAsync(_target, cancellationToken: Token);
		NetConfResult config = await client.GetConfigAsync(_target, NetConfDatastore.Running, new() { Subtree = "<system xmlns=\"urn:example\"/>" }, Token);
		NetConfCapabilities capabilities = await client.GetCapabilitiesAsync(_target, Token);

		Assert.Contains("<name>r1</name>", all.Xml, StringComparison.Ordinal);
		Assert.Contains("<name>r1</name>", config.Xml, StringComparison.Ordinal);
		Assert.True(capabilities.SupportsBase11);
		Assert.True(capabilities.SupportsCandidate);
	}

	/// <summary>A filter that is not acceptable costs no connection.</summary>
	[Fact]
	public async Task AnUnacceptableFilter_ConnectsNothing()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => provider.GetRequiredService<INetConfClient>().GetAsync(_target, new() { Subtree = "<a>" }, Token));

		Assert.Equal(0, connector.Server.ConnectionsOpened);
	}

	/// <summary>The probe connects, exchanges the hello messages and closes, and leaves nothing in the pool.</summary>
	[Fact]
	public async Task ProbeAsync_ConnectsAndCloses()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		DeviceProbeResult result = await client.ProbeAsync(_target, Token);
		_ = await client.ProbeAsync(_target, Token);

		Assert.True(result.Connected);
		Assert.Equal("netconf-tls", result.Protocol);
		Assert.Equal(2, connector.Server.ConnectionsOpened);
		Assert.Equal(2, Sent(connector, "close-session"));
	}

	/// <summary>A held session is one connection and one slot for its reads; disposing it closes the session and never throws.</summary>
	[Fact]
	public async Task OpenAsync_HoldsOneSession()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using ServiceProvider provider = Provider(connector);
		INetConfClient client = provider.GetRequiredService<INetConfClient>();

		INetConfSession session = await client.OpenAsync(_target, Token);
		_ = await session.GetAsync(cancellationToken: Token);
		_ = await session.GetConfigAsync(NetConfDatastore.Running, cancellationToken: Token);
		Assert.True(session.Capabilities.SupportsBase11);
		Assert.Equal(1, connector.Server.ConnectionsOpened);

		await session.DisposeAsync();
		await session.DisposeAsync();

		Assert.Equal(1, Sent(connector, "close-session"));
		_ = await Assert.ThrowsAsync<ObjectDisposedException>(() => session.GetAsync(cancellationToken: Token));
	}

	/// <summary>Without a registered connector the TLS connector is used, which reads the client certificate before it connects.</summary>
	[Fact]
	public async Task WithoutARegisteredConnector_TheTlsConnectorIsUsed()
	{
		ServiceCollection services = new();
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol();
		await using ServiceProvider provider = services.BuildServiceProvider();

		_ = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => provider.GetRequiredService<INetConfClient>().GetAsync(_target, cancellationToken: Token));
	}
}
