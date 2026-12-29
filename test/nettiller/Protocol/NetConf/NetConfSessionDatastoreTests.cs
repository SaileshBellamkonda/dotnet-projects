// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Telemetry;
using GoldBull.NetTiller.Protocol.NetConf.Loopback;

using static GoldBull.NetTiller.Protocol.NetConf.NetConfTestCapabilities;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the datastore operations of a session (RFC 6241 sections 7.3 to 7.6, 8.3 and 8.6).</summary>
public sealed class NetConfSessionDatastoreTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <summary>Each datastore is locked and unlocked, the tracker follows, and the change is noted before its bytes.</summary>
	/// <param name="datastore">The datastore.</param>
	[Theory]
	[InlineData(NetConfDatastore.Running)]
	[InlineData(NetConfDatastore.Candidate)]
	[InlineData(NetConfDatastore.Startup)]
	public async Task LockAndUnlock(NetConfDatastore datastore)
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using NetConfSession session = await OpenAsync(connector);
		List<int> noted = [];

		_ = await session.LockAsync(datastore, () => noted.Add(connector.Server.RequestsSeen), Token);
		Assert.Equal([datastore], session.Locks.Held);
		_ = await session.UnlockAsync(datastore, cancellationToken: Token);

		Assert.False(session.Locks.Any);
		Assert.Equal([0], noted);
		Assert.Equal(["lock", "unlock"], Operations(connector.Server));
	}

	/// <summary>A denied lock is busy, names its owner and is not tracked.</summary>
	[Fact]
	public async Task ADeniedLock()
	{
		await using NetConfLoopbackConnector connector = Connector();
		await using NetConfSession owner = await OpenAsync(connector);
		await using NetConfSession other = await OpenAsync(connector);
		_ = await owner.LockAsync(NetConfDatastore.Candidate, cancellationToken: Token);

		DeviceBusyException failure = await Assert.ThrowsAsync<DeviceBusyException>(() => other.LockAsync(NetConfDatastore.Candidate, cancellationToken: Token));

		Assert.Equal(owner.SessionId, failure.GetNetConfLockOwner());
		Assert.False(other.Locks.Any);
		Assert.False(other.IsBroken);
	}

	/// <summary>Validate, discard, copy and delete do what they say.</summary>
	[Fact]
	public async Task TheDatastoreOperations()
	{
		await using NetConfLoopbackConnector connector = Connector();
		NetConfLoopbackServer server = connector.Server;
		server.Datastores.Load("candidate", CHANGE);
		await using NetConfSession session = await OpenAsync(connector);

		_ = await session.ValidateAsync(NetConfDatastore.Candidate, Token);
		_ = await session.DiscardChangesAsync(cancellationToken: Token);
		Assert.Equal(server.Datastores.Read("running"), server.Datastores.Read("candidate"));

		server.Datastores.Load("running", CHANGE);
		_ = await session.CopyConfigAsync(NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: Token);
		Assert.Contains("new", server.Datastores.Read("startup"), StringComparison.Ordinal);
		_ = await session.DeleteConfigAsync(cancellationToken: Token);
		Assert.Empty(server.Datastores.Read("startup"));

		server.RejectsConfig = static _ => true;
		_ = await Assert.ThrowsAsync<DeviceConfigException>(() => session.ValidateAsync(NetConfDatastore.Candidate, Token));
	}

	/// <summary>What the server did not advertise is not sent.</summary>
	[Fact]
	public async Task WithoutTheCapability_NothingIsSent()
	{
		await using NetConfLoopbackConnector connector = Connector("xpath:1.0");
		await using NetConfSession session = await OpenAsync(connector);

		Func<Task>[] calls =
		[
			() => session.LockAsync(NetConfDatastore.Candidate, cancellationToken: Token),
			() => session.UnlockAsync(NetConfDatastore.Startup, cancellationToken: Token),
			() => session.ValidateAsync(NetConfDatastore.Running, Token),
			() => session.DiscardChangesAsync(cancellationToken: Token),
			() => session.DeleteConfigAsync(cancellationToken: Token),
			() => session.CopyConfigAsync(NetConfDatastore.Running, NetConfDatastore.Startup, cancellationToken: Token),
			() => session.CopyConfigAsync(NetConfDatastore.Candidate, NetConfDatastore.Running, cancellationToken: Token),
			() => session.CancelCommitAsync("0123456789abcdef", cancellationToken: Token),
		];
		foreach (Func<Task> call in calls)
		{
			_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(call);
		}

		Assert.Equal(0, connector.Server.RequestsSeen);
	}

	/// <summary>A held session that forgets its lock releases it when it is disposed, with a warning that holds no text of the device.</summary>
	[Fact]
	public async Task DisposingAHeldSession_ReleasesAForgottenLock()
	{
		await using NetConfLoopbackConnector connector = Connector();
		using ListLoggerProvider log = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<INetConfConnector>(connector).AddLogging(log);
		_ = services.AddNetTiller(static options => options.DeviceType = "generic").UseNetConfProtocol();
		await using ServiceProvider provider = services.BuildServiceProvider();
		DeviceTarget target = new("device.invalid") { Credentials = new("netops") { ClientCertificatePem = "c", ClientCertificateKeyPem = "k" } };

		INetConfSession session = await provider.GetRequiredService<INetConfClient>().OpenAsync(target, Token);
		_ = await session.LockAsync(NetConfDatastore.Candidate, Token);
		await session.DisposeAsync();

		Assert.Null(connector.Server.Locks.Owner("candidate"));
		(LogLevel level, string message) = Assert.Single(log.Entries, static entry => entry.Level == LogLevel.Warning && entry.Message.Contains("lock", StringComparison.Ordinal));
		Assert.Equal(LogLevel.Warning, level);
		Assert.DoesNotContain("urn:", message, StringComparison.Ordinal);
	}

	/// <summary>The block of the log events of the package is free.</summary>
	[Fact]
	public void TheLogEventBlock_IsFree() => Assert.Empty(LogEventBlocks.Check(NetConfLog.OWNER, NetConfLog.Block));
}
