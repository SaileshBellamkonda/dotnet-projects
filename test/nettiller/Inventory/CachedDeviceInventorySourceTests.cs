// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// Tests of <see cref="CachedDeviceInventorySource"/> on a manual clock: the time to live, the limit of a stale listing, one read for concurrent callers, and a caller that gives up.
/// </summary>
/// <remarks>
/// The expectations come from the rules of the type: a listing younger than the time to live does not read the inner source, a failed refresh serves the last listing until the time to live plus the stale limit have passed,
/// and callers that need a read share it.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class CachedDeviceInventorySourceTests
{
	private const int CALLERS = 8;

	private static readonly TimeSpan _timeToLive = TimeSpan.FromMinutes(5);

	private static readonly TimeSpan _maxStale = TimeSpan.FromHours(1);

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceInventoryEntry Entry(string name) => new() { Name = name, Host = "192.0.2.1" };

	private static CachedDeviceInventorySource Cache(StubInventorySource inner, ManualTimeProvider clock, TimeSpan? maxStale = null) =>
		new(inner, new InventoryCacheOptions { TimeToLive = _timeToLive, MaxStale = maxStale ?? _maxStale }, clock);

	/// <summary>
	/// Verifies that a listing younger than the time to live is served without reading the inner source.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WithinTheTimeToLive_ReadsTheInnerSourceOnce()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock);
		DateTimeOffset readAt = clock.GetUtcNow();
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Entries = [Entry("sw-b")];
		clock.Advance(_timeToLive - TimeSpan.FromSeconds(1));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(cache, Ct);

		// Assert
		Assert.Equal("sw-a", Assert.Single(listed).Name);
		Assert.Equal(1, inner.Listings);
		Assert.Equal(readAt, cache.LastRefreshedAt);
		Assert.False(cache.IsStale);
	}

	/// <summary>
	/// Verifies that a listing older than the time to live is read again.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_AfterTheTimeToLive_ReadsTheInnerSourceAgain()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Entries = [Entry("sw-b")];
		clock.Advance(_timeToLive + TimeSpan.FromSeconds(1));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(cache, Ct);

		// Assert
		Assert.Equal("sw-b", Assert.Single(listed).Name);
		Assert.Equal(2, inner.Listings);
		Assert.Equal(clock.GetUtcNow(), cache.LastRefreshedAt);
	}

	/// <summary>
	/// Verifies that <see cref="CachedDeviceInventorySource.RefreshAsync"/> reads the inner source whatever the age of the listing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RefreshAsync_OfAFreshListing_ReadsTheInnerSourceAgain()
	{
		// Arrange
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, new ManualTimeProvider());
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Entries = [Entry("sw-b")];

		// Act
		await cache.RefreshAsync(Ct);
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(cache, Ct);

		// Assert
		Assert.Equal("sw-b", Assert.Single(listed).Name);
		Assert.Equal(2, inner.Listings);
	}

	/// <summary>
	/// Verifies that a failed refresh serves the last listing, marked stale, while it is younger than the time to live plus the stale limit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenARefreshFailsWithinTheStaleLimit_ServesTheLastListingAsStale()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock);
		DateTimeOffset readAt = clock.GetUtcNow();
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;
		clock.Advance(_timeToLive + TimeSpan.FromMinutes(30));

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(cache, Ct);

		// Assert
		Assert.Equal("sw-a", Assert.Single(listed).Name);
		Assert.Equal(2, inner.Listings);
		Assert.True(cache.IsStale);
		Assert.Equal(readAt, cache.LastRefreshedAt);
	}

	/// <summary>
	/// Verifies that a failed refresh throws once the last listing is older than the time to live plus the stale limit.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenARefreshFailsPastTheStaleLimit_Throws()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;
		clock.Advance(_timeToLive + _maxStale + TimeSpan.FromSeconds(1));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => InventoryListings.ReadAsync(cache, Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.Equal(2, inner.Listings);
	}

	/// <summary>
	/// Verifies that a stale limit of zero never serves a stale listing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WithAStaleLimitOfZero_ThrowsAsSoonAsARefreshFails()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock, TimeSpan.Zero);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;
		clock.Advance(_timeToLive + TimeSpan.FromSeconds(1));

		// Act
		Exception? failure = await Record.ExceptionAsync(() => InventoryListings.ReadAsync(cache, Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.Equal(2, inner.Listings);
	}

	/// <summary>
	/// Verifies that callers that list at the same time share one read of the inner source.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_FromSeveralCallersAtOnce_ReadsTheInnerSourceOnce()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		StubInventorySource inner = new("inner", Entry("sw-a")) { Gate = gate.Task };
		CachedDeviceInventorySource cache = Cache(inner, new ManualTimeProvider());

		// Act
		Task<List<DeviceInventoryEntry>>[] callers = [.. Enumerable.Range(0, CALLERS).Select(_ => InventoryListings.ReadAsync(cache, Ct))];
		gate.SetResult();
		List<DeviceInventoryEntry>[] listings = await Task.WhenAll(callers);

		// Assert
		Assert.All(listings, static listed => Assert.Equal("sw-a", Assert.Single(listed).Name));
		Assert.Equal(1, inner.Listings);
	}

	/// <summary>
	/// Verifies that a caller that cancels while the inner source is being read does not cancel the read that the other callers wait for.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenOneCallerIsCancelled_GivesTheOthersTheListing()
	{
		// Arrange
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		StubInventorySource inner = new("inner", Entry("sw-a")) { Gate = gate.Task };
		CachedDeviceInventorySource cache = Cache(inner, new ManualTimeProvider());
		using CancellationTokenSource abandoned = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task<List<DeviceInventoryEntry>> first = InventoryListings.ReadAsync(cache, abandoned.Token);
		Task<List<DeviceInventoryEntry>> second = InventoryListings.ReadAsync(cache, Ct);

		// Act
		await abandoned.CancelAsync();
		gate.SetResult();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		Assert.Equal("sw-a", Assert.Single(await second).Name);
		Assert.Equal(1, inner.Listings);
	}
}
