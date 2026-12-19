// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Net.Sockets;

namespace GoldBull.NetTiller.Leasing.PostgreSQL;

/// <summary>What <see cref="PostgreSqlLeaseStore"/> does when the database cannot be reached, which needs no database.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
public sealed class PostgreSqlLeaseStoreTests
{
	private const string CALL_FAILED = "The PostgreSQL lease store could not complete the call.";

	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceLeaseClaim Claim => new() { Key = "DIRECT:22", Capacity = 1, Ttl = TimeSpan.FromSeconds(30) };

	private static DeviceLeaseGrant Grant => new() { Key = "DIRECT:22", Slots = 1, FenceToken = 1, Ttl = TimeSpan.FromSeconds(30) };

	private static NpgsqlDataSource DataSourceAt(int port) =>
		NpgsqlDataSource.Create(string.Create(CultureInfo.InvariantCulture, $"Host=127.0.0.1;Port={port};Username=lease;Password=lease;Database=lease;Timeout=60;SSL Mode=Disable;GSS Encryption Mode=Disable"));

	/// <summary>
	/// Verifies that the store refuses a missing data source.
	/// </summary>
	[Fact]
	public void Constructor_WithANullDataSource_Throws()
	{
		ArgumentNullException failure = Assert.Throws<ArgumentNullException>(static () => new PostgreSqlLeaseStore(null!));

		Assert.Equal("dataSource", failure.ParamName);
	}

	/// <summary>
	/// Verifies that every call on a database that cannot be reached throws the store exception of the contract, with the error of the driver as its cause.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EveryCall_OfAnUnreachableDatabase_ThrowsAStoreExceptionWithTheCause()
	{
		// Port 1 of the loopback has no listener, so the connect is refused at once.
		await using NpgsqlDataSource dataSource = DataSourceAt(1);
		PostgreSqlLeaseStore store = new(dataSource);

		DeviceLeaseStoreException acquire = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.TryAcquireAsync(Claim, Ct));
		DeviceLeaseStoreException renew = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.RenewAsync(Grant, Ct));
		DeviceLeaseStoreException release = await Assert.ThrowsAsync<DeviceLeaseStoreException>(async () => await store.ReleaseAsync(Grant, Ct));
		DeviceLeaseStoreException schema = await Assert.ThrowsAsync<DeviceLeaseStoreException>(() => store.EnsureSchemaAsync(Ct));

		Assert.All(
			new[] { acquire, renew, release, schema },
			static failure =>
			{
				Assert.Equal(CALL_FAILED, failure.Message);
				_ = Assert.IsType<NpgsqlException>(failure.InnerException, exactMatch: false);
			});
	}

	/// <summary>
	/// Verifies that a call with a token that is already cancelled ends as cancelled before the store opens a connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task EveryCall_WithACancelledToken_IsCancelledBeforeAnythingIsOpened()
	{
		await using NpgsqlDataSource dataSource = DataSourceAt(1);
		PostgreSqlLeaseStore store = new(dataSource);
		CancellationToken cancelled = new(canceled: true);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await store.TryAcquireAsync(Claim, cancelled));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await store.RenewAsync(Grant, cancelled));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => await store.ReleaseAsync(Grant, cancelled));
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.EnsureSchemaAsync(cancelled));
	}

	/// <summary>
	/// Verifies that a cancellation ends a claim at once while the server has not answered the handshake of the connection.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TryAcquire_CancelledWhileTheHandshakeIsPending_EndsAtOnce()
	{
		// A server that takes the connection and never answers: the connect timeout of the data source is far longer than the test waits.
		using TcpListener silent = new(IPAddress.Loopback, 0);
		silent.Start();
		await using NpgsqlDataSource dataSource = DataSourceAt(((IPEndPoint)silent.LocalEndpoint).Port);
		PostgreSqlLeaseStore store = new(dataSource);
		using CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		Task<DeviceLeaseAcquisition> pending = store.TryAcquireAsync(Claim, stop.Token).AsTask();
		using TcpClient accepted = await silent.AcceptTcpClientAsync(Ct);
		await stop.CancelAsync();

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pending.WaitAsync(_patience, Ct));
	}
}
