// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Protocol.NetConf.Loopback;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of <c>get</c>, <c>get-config</c>, <c>close-session</c> and <c>kill-session</c> (RFC 6241 sections 7.1, 7.7, 7.8 and 7.9).</summary>
public sealed class NetConfSessionReadTests
{
	private const string CONFIG = "<system xmlns=\"urn:example\"><name>r1</name></system>";

	private static readonly NetConfFilter _subtree = new() { Subtree = "<system xmlns=\"urn:example\"/>" };

	private static readonly NetConfFilter _xpath = new() { XPath = "/e:system/e:name", Namespaces = new Dictionary<string, string> { ["e"] = "urn:example" } };

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private static NetConfLoopbackConnector Connector(params string[] capabilities)
	{
		NetConfLoopbackConnector connector = new(["base:1.1", .. capabilities]);
		foreach (string store in new[] { "running", "candidate", "startup" })
		{
			connector.Server.Datastores.Load(store, CONFIG.Replace("r1", store, StringComparison.Ordinal));
		}

		connector.Server.Datastores.Load("state", "<state xmlns=\"urn:example\"/>");
		return connector;
	}

	private static async Task<NetConfSession> OpenAsync(NetConfLoopbackConnector connector) =>
		await NetConfSession.OpenAsync(await connector.ConnectAsync(null!, Token), new(), TimeProvider.System, Token);

	/// <summary>A read of each datastore that the server has; only <c>get</c> has the state data.</summary>
	/// <param name="source">The datastore.</param>
	/// <param name="name">What the datastore holds.</param>
	[Theory]
	[InlineData(NetConfDatastore.Running, "running")]
	[InlineData(NetConfDatastore.Candidate, "candidate")]
	[InlineData(NetConfDatastore.Startup, "startup")]
	public async Task GetConfigAsync_ReadsTheDatastore(NetConfDatastore source, string name)
	{
		await using NetConfLoopbackConnector connector = Connector("candidate:1.0", "startup:1.0");
		await using NetConfSession session = await OpenAsync(connector);

		NetConfResult result = await session.GetConfigAsync(source, cancellationToken: Token);
		NetConfResult all = await session.GetAsync(cancellationToken: Token);

		Assert.Contains($"<name>{name}</name>", result.Xml, StringComparison.Ordinal);
		Assert.DoesNotContain("<state", result.Xml, StringComparison.Ordinal);
		Assert.Contains("<state", all.Xml, StringComparison.Ordinal);
		Assert.False(result.Truncated);
		Assert.Empty(result.Errors);
	}

	/// <summary>A datastore or a filter that the server did not advertise is refused and nothing is sent (sections 8.3, 8.7 and 8.9).</summary>
	[Fact]
	public async Task WithoutTheCapability_NothingIsSent()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using NetConfSession session = await OpenAsync(connector);

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.GetConfigAsync(NetConfDatastore.Candidate, cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.GetConfigAsync(NetConfDatastore.Startup, cancellationToken: Token));
		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.GetAsync(_xpath, Token));

		Assert.Equal(0, connector.Server.RequestsSeen);
		Assert.False(session.IsBroken);
	}

	/// <summary>Both kinds of filter select.</summary>
	[Fact]
	public async Task GetConfigAsync_AppliesTheFilter()
	{
		await using NetConfLoopbackConnector connector = Connector("xpath:1.0");
		connector.Server.Datastores.Load("running", "<system xmlns=\"urn:example\"><name>r1</name><mtu>9</mtu></system>");
		await using NetConfSession session = await OpenAsync(connector);

		NetConfResult byPath = await session.GetConfigAsync(NetConfDatastore.Running, _xpath, Token);
		NetConfResult bySubtree = await session.GetAsync(_subtree, Token);

		Assert.DoesNotContain("mtu", byPath.Xml, StringComparison.Ordinal);
		Assert.Contains("<mtu>9</mtu>", bySubtree.Xml, StringComparison.Ordinal);
	}

	/// <summary>An error fails the read with its kind; warnings alone do not, and are on the result.</summary>
	[Fact]
	public async Task ErrorsAndWarnings()
	{
		const string WARNING = "<rpc-error><error-tag>operation-failed</error-tag><error-severity>warning</error-severity></rpc-error>";
		(NetConfScriptedPeer peer, NetConfSession session) = await NetConfScriptedPeer.OpenAsync(static id => NetConfScriptedPeer.Reply(id, id switch
		{
			"1" => WARNING + "<data><a/></data>",
			"2" => WARNING + "<rpc-error><error-tag>access-denied</error-tag><error-severity>error</error-severity></rpc-error>",
			_ => "<ok/>",
		}));
		await using NetConfScriptedPeer peerScope = peer;
		await using NetConfSession sessionScope = session;

		Assert.Single((await session.GetAsync(cancellationToken: Token)).Errors);
		_ = await Assert.ThrowsAsync<DeviceAuthorizationException>(() => session.GetAsync(cancellationToken: Token));
		Assert.False(session.IsBroken);
		_ = await Assert.ThrowsAsync<DeviceProtocolException>(() => session.GetAsync(cancellationToken: Token));
		Assert.True(session.IsBroken);
	}

	/// <summary>The session is closed by the server after <c>close-session</c>, and the stream is disposed also when no reply comes.</summary>
	/// <param name="silent">Whether the server does not answer.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task CloseAsync_ClosesTheSession(bool silent)
	{
		ManualTimeProvider time = new();
		await using NetConfLoopbackConnector connector = Connector();
		NetConfSession session = await NetConfSession.OpenAsync(await connector.ConnectAsync(null!, Token), new(), time, Token);
		if (silent)
		{
			connector.Server.Inject(NetConfServerFault.NoReply);
		}

		static bool IsClose(NetConfServerMessage entry) => entry.FromClient && entry.Text.Contains("close-session", StringComparison.Ordinal);
		Task close = session.CloseAsync().AsTask();

		// The server reads on its own thread, so the close must not time out before the request has arrived there.
		while (!connector.Server.Log.Any(IsClose))
		{
			await Task.Delay(10, Token);
		}

		await time.AdvanceUntilCompletedAsync(close, TimeSpan.FromSeconds(1), maxSteps: 100);
		await close;

		Assert.Contains(connector.Server.Log, IsClose);
		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => session.GetAsync(cancellationToken: Token));
	}

	/// <summary>Another session is killed; an id of 0 is refused here, and the own one by the server.</summary>
	[Fact]
	public async Task KillSessionAsync()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using NetConfSession victim = await OpenAsync(connector);
		await using NetConfSession killer = await OpenAsync(connector);

		_ = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => killer.KillSessionAsync(0, Token));
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => killer.KillSessionAsync(killer.SessionId, Token));
		await killer.KillSessionAsync(victim.SessionId, Token);

		_ = await Assert.ThrowsAsync<DeviceConnectionException>(() => victim.GetAsync(cancellationToken: Token));
	}
}
