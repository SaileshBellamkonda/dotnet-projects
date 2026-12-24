// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Threading.Channels;

namespace GoldBull.NetTiller.Inventory;

/// <summary>
/// The tests of the cached source beyond its ages: what a listing with details keeps, what a refused token does, the warning about a stale listing, and reads that nobody waits for any longer.
/// </summary>
public sealed partial class CachedDeviceInventorySourceTests
{
	// No test waits for time to pass. This bound only turns a signal that never comes into a failure instead of a hang.
	private static readonly TimeSpan _guard = TimeSpan.FromSeconds(30);

	private static StubDetailedInventorySource Detailed() => new("server", Entry("sw-a"))
	{
		ServerIdentity = new("netbox", new Uri("https://inventory.example/")),
		Listing = new()
		{
			Entries = [Entry("sw-a")],
			SkippedDevices = [new() { Source = "server", Name = "sw-x", Reason = SkippedDeviceReason.MissingAddress }],
			ServerFilters = [new("server", "site", "berlin")],
		},
	};

	private static CachedDeviceInventorySource CacheOf(IDeviceInventorySource inner, ManualTimeProvider clock, ILogger<CachedDeviceInventorySource>? logger = null) =>
		new(inner, new InventoryCacheOptions { TimeToLive = _timeToLive, MaxStale = _maxStale }, clock, logger);

	#region What is kept

	/// <summary>
	/// Verifies that the cache reports the server of its source, so that a composite treats it as that server.
	/// </summary>
	[Fact]
	public void ServerIdentity_OfACachedSource_IsThatOfTheInnerSource()
	{
		// Arrange
		StubDetailedInventorySource server = Detailed();

		// Act and Assert
		Assert.Equal(server.ServerIdentity, CacheOf(server, new ManualTimeProvider()).ServerIdentity);
		Assert.Null(CacheOf(new StubInventorySource("plain"), new ManualTimeProvider()).ServerIdentity);
	}

	/// <summary>
	/// Verifies that the skipped devices and filters are kept with the entries, and that only a listing served after a failed read says it is stale.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_OfAStaleListing_KeepsTheDetailsAndSaysSo()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubDetailedInventorySource server = Detailed();
		CachedDeviceInventorySource cache = CacheOf(server, clock);
		InventoryListing fresh = await cache.ListDetailedAsync(Ct);
		server.Failure = new InvalidDataException("fixed text");
		clock.Advance(_timeToLive);

		// Act
		InventoryListing stale = await cache.ListDetailedAsync(Ct);

		// Assert
		Assert.False(fresh.IsStale);
		Assert.True(stale.IsStale);
		Assert.Equal("sw-x", Assert.Single(stale.SkippedDevices).Name);
		_ = Assert.Single(stale.ServerFilters);
		Assert.Equal("sw-a", Assert.Single(stale.Entries).Name);
	}

	/// <summary>
	/// Verifies the edges of the two ages: at the time to live a listing is read again, and at the time to live plus the stale limit it is still served when that read fails.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_AtTheEndOfTheStaleLimit_StillServesTheListing()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;
		clock.Advance(_timeToLive + _maxStale);

		// Act
		List<DeviceInventoryEntry> listed = await InventoryListings.ReadAsync(cache, Ct);

		// Assert
		_ = Assert.Single(listed);
		Assert.Equal(2, inner.Listings);
	}

	/// <summary>
	/// Verifies that the largest stale limit does not overflow.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WithTheLargestStaleLimit_ServesTheStaleListing()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock, TimeSpan.MaxValue);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;
		clock.Advance(TimeSpan.FromDays(400));

		// Act and Assert
		_ = Assert.Single(await InventoryListings.ReadAsync(cache, Ct));
	}

	/// <summary>
	/// Verifies that a negative age is refused.
	/// </summary>
	[Fact]
	public void Constructor_WithANegativeAge_Throws()
	{
		// Arrange
		StubInventorySource inner = new("inner");

		// Act and Assert
		_ = Assert.Throws<ArgumentOutOfRangeException>("options", () => new CachedDeviceInventorySource(inner, new InventoryCacheOptions { TimeToLive = TimeSpan.FromSeconds(-1) }));
		_ = Assert.Throws<ArgumentOutOfRangeException>("options", () => new CachedDeviceInventorySource(inner, new InventoryCacheOptions { MaxStale = TimeSpan.FromSeconds(-1) }));
	}

	/// <summary>
	/// Verifies that without a kept listing the failure of the source reaches the caller as it is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenTheFirstReadFails_ThrowsTheExceptionOfTheSource()
	{
		// Arrange
		InvalidDataException cause = new("fixed text");
		CachedDeviceInventorySource cache = CacheOf(new StubDetailedInventorySource("server") { Failure = cause }, new ManualTimeProvider());

		// Act
		Exception? failure = await Record.ExceptionAsync(() => cache.ListDetailedAsync(Ct));

		// Assert
		Assert.Same(cause, failure);
		Assert.Null(cache.LastRefreshedAt);
	}

	/// <summary>
	/// Verifies that a forced read that fails throws, and leaves a listing that is still young as it is.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RefreshAsync_WhenItFailsWhileTheListingIsYoung_ThrowsAndKeepsItFresh()
	{
		// Arrange
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, new ManualTimeProvider());
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;

		// Act
		Exception? failure = await Record.ExceptionAsync(() => cache.RefreshAsync(Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.False(cache.IsStale);
		_ = Assert.Single(await InventoryListings.ReadAsync(cache, Ct));
		Assert.Equal(2, inner.Listings);
	}

	/// <summary>
	/// Verifies that a forced read that fails for an old listing throws too, although the listing is still served as stale.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RefreshAsync_WhenItFailsForAnOldListing_Throws()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = Cache(inner, clock);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		inner.Fails = true;
		clock.Advance(_timeToLive);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => cache.RefreshAsync(Ct));

		// Assert
		Assert.NotNull(failure);
		Assert.True(cache.IsStale);
	}

	#endregion

	#region A refused token

	/// <summary>
	/// Verifies that a refused token drops the kept listing at once, and that later callers are told the same until a read succeeds.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_AfterARefusedToken_ServesNothingUntilAReadSucceeds()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubDetailedInventorySource server = Detailed();
		CachedDeviceInventorySource cache = CacheOf(server, clock);
		_ = await cache.ListDetailedAsync(Ct);
		server.Failure = new InventoryAuthenticationException();
		clock.Advance(_timeToLive);

		// Act
		_ = await Assert.ThrowsAsync<InventoryAuthenticationException>(() => cache.ListDetailedAsync(Ct));
		server.Failure = new InvalidDataException("fixed text");
		Exception? later = await Record.ExceptionAsync(() => cache.ListDetailedAsync(Ct));
		DateTimeOffset? refreshedWhileRefused = cache.LastRefreshedAt;
		server.Failure = null;
		InventoryListing again = await cache.ListDetailedAsync(Ct);

		// Assert
		_ = Assert.IsType<InventoryAuthenticationException>(later);
		Assert.Null(refreshedWhileRefused);
		Assert.False(cache.IsStale);
		Assert.False(again.IsStale);
		_ = Assert.Single(again.Entries);
	}

	/// <summary>
	/// Verifies that the refusal that is kept for later callers does not collect a longer stack trace with every one of them, which would grow for as long as a token stays revoked.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_ForManyCallersAfterARefusal_DoesNotGrowItsStackTrace()
	{
		// Arrange
		StubDetailedInventorySource server = new("server") { Failure = new InventoryAuthenticationException() };
		CachedDeviceInventorySource cache = CacheOf(server, new ManualTimeProvider());
		_ = await Assert.ThrowsAsync<InventoryAuthenticationException>(() => cache.ListDetailedAsync(Ct));
		server.Failure = new InvalidDataException("fixed text");
		int early = (await Assert.ThrowsAsync<InventoryAuthenticationException>(() => cache.ListDetailedAsync(Ct))).StackTrace!.Length;

		// Act
		int late = 0;
		for (int call = 0; call < 50; call++)
		{
			late = (await Assert.ThrowsAsync<InventoryAuthenticationException>(() => cache.ListDetailedAsync(Ct))).StackTrace!.Length;
		}

		// Assert
		Assert.InRange(late, 1, early * 3);
	}

	/// <summary>
	/// Verifies that a token refused by a forced read drops a listing that is still young.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task RefreshAsync_WhenTheTokenIsRefused_DropsAYoungListing()
	{
		// Arrange
		StubDetailedInventorySource server = Detailed();
		CachedDeviceInventorySource cache = CacheOf(server, new ManualTimeProvider());
		_ = await cache.ListDetailedAsync(Ct);
		server.Failure = new InventoryAuthenticationException();

		// Act
		_ = await Assert.ThrowsAsync<InventoryAuthenticationException>(() => cache.RefreshAsync(Ct));

		// Assert
		_ = await Assert.ThrowsAsync<InventoryAuthenticationException>(() => cache.ListDetailedAsync(Ct));
	}

	/// <summary>
	/// Verifies that a refusal inside the failure of a composite whose every source failed is found, or the listing of a revoked token would be served on.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_WhenACompositeFailsWithARefusalInside_DropsTheKeptListing()
	{
		// Arrange
		ManualTimeProvider clock = new();
		StubDetailedInventorySource one = new("one", Entry("sw-a"));
		StubDetailedInventorySource two = new("two", Entry("sw-b"));
		CompositeDeviceInventorySource composite = new("all", [one, two], new CompositeInventoryOptions { OnSourceFailure = InventorySourceFailureMode.Skip });
		CachedDeviceInventorySource cache = CacheOf(composite, clock);
		_ = await cache.ListDetailedAsync(Ct);
		one.Failure = new InvalidDataException("fixed text");
		InventoryAuthenticationException refusal = new();
		two.Failure = refusal;
		clock.Advance(_timeToLive);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => cache.ListDetailedAsync(Ct));

		// Assert
		Assert.Same(refusal, failure);
		Assert.Null(cache.LastRefreshedAt);
	}

	#endregion

	#region The warning

	/// <summary>
	/// Verifies that one failed read that several callers share logs one warning, with fixed text and no exception.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenASharedReadFails_WarnsOnce()
	{
		// Arrange
		ManualTimeProvider clock = new();
		ListLogger<CachedDeviceInventorySource> logger = new();
		StubInventorySource inner = new("inner", Entry("sw-a"));
		CachedDeviceInventorySource cache = CacheOf(inner, clock, logger);
		_ = await InventoryListings.ReadAsync(cache, Ct);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		inner.Gate = gate.Task;
		inner.Fails = true;
		clock.Advance(_timeToLive);

		// Act
		Task<List<DeviceInventoryEntry>>[] callers = [.. Enumerable.Range(0, CALLERS).Select(_ => InventoryListings.ReadAsync(cache, Ct))];
		gate.SetResult();
		List<DeviceInventoryEntry>[] listings = await Task.WhenAll(callers);

		// Assert
		Assert.All(listings, static listed => Assert.Single(listed));
		(LogLevel level, int id, string text, Exception? exception) = Assert.Single(logger.Entries);
		Assert.Equal((LogLevel.Warning, 15001), (level, id));
		Assert.Equal("The inventory source inner could not be read again, so the last listing is served as stale.", text);
		Assert.Null(exception);
	}

	#endregion

	#region Reads that nobody waits for

	/// <summary>
	/// Verifies that the read ends when its only caller gives up, so that a source that never answers cannot hold up every later caller, and that the next caller reads anew.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenTheOnlyCallerIsCancelled_CancelsTheRead()
	{
		// Arrange
		StubInventorySource inner = new("inner", Entry("sw-a")) { Gate = new TaskCompletionSource().Task };
		CachedDeviceInventorySource cache = Cache(inner, new ManualTimeProvider());
		using CancellationTokenSource abandoned = new();
		Task<List<DeviceInventoryEntry>> only = InventoryListings.ReadAsync(cache, abandoned.Token);
		CancellationToken read = await inner.Started.Task.WaitAsync(_guard, Ct);

		// Act
		await abandoned.CancelAsync();

		// Assert
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => only);
		Assert.True(read.IsCancellationRequested);
		inner.Gate = Task.CompletedTask;
		_ = Assert.Single(await InventoryListings.ReadAsync(cache, Ct));
	}

	/// <summary>
	/// Verifies that a read that was given up and answers late, because its source does not observe the cancellation, does not replace a newer listing.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListAsync_WhenAnAbandonedReadAnswersLate_KeepsTheNewerListing()
	{
		// Arrange
		DeafSource inner = new();
		CachedDeviceInventorySource cache = CacheOf(inner, new ManualTimeProvider());
		using CancellationTokenSource abandoned = new();
		Task<List<DeviceInventoryEntry>> first = InventoryListings.ReadAsync(cache, abandoned.Token);
		TaskCompletionSource<string> old = await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct);
		await abandoned.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
		Task<List<DeviceInventoryEntry>> second = InventoryListings.ReadAsync(cache, Ct);
		(await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct)).SetResult("sw-new");
		_ = await second.WaitAsync(_guard, Ct);

		// Act. A thread of the pool has no synchronization context, so the whole rest of the old read runs inside this call and is over when it returns.
		await Task.Run(() => old.SetResult("sw-old"), Ct);

		// Assert
		Assert.Equal("sw-new", Assert.Single(await InventoryListings.ReadAsync(cache, Ct)).Name);
	}

	/// <summary>
	/// Verifies that a refusal counts also when it comes back from a read that nobody waits for any longer, or a later read that cannot connect would serve the listing of a revoked token.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_AfterARefusalFromAnAbandonedRead_ServesNoStaleListing()
	{
		// Arrange
		ManualTimeProvider clock = new();
		DeafSource inner = new();
		CachedDeviceInventorySource cache = CacheOf(inner, clock);
		Task<InventoryListing> filled = cache.ListDetailedAsync(Ct);
		(await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct)).SetResult("sw-a");
		_ = await filled.WaitAsync(_guard, Ct);
		clock.Advance(_timeToLive);
		using CancellationTokenSource abandoned = new();
		Task<InventoryListing> given = cache.ListDetailedAsync(abandoned.Token);
		TaskCompletionSource<string> refused = await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct);
		await abandoned.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => given);

		// Act
		await Task.Run(() => refused.SetException(new InventoryAuthenticationException()), Ct);
		Task<InventoryListing> later = cache.ListDetailedAsync(Ct);
		(await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct)).SetException(new InvalidDataException("fixed text"));

		// Assert
		_ = await Assert.ThrowsAsync<InventoryAuthenticationException>(() => later.WaitAsync(_guard, Ct));
		Assert.Null(cache.LastRefreshedAt);
	}

	/// <summary>
	/// Verifies that a refusal that comes back after a newer read has succeeded is ignored: that read has shown the credential to be good.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task ListDetailedAsync_AfterARefusalOlderThanASuccessfulRead_KeepsServing()
	{
		// Arrange
		DeafSource inner = new();
		CachedDeviceInventorySource cache = CacheOf(inner, new ManualTimeProvider());
		using CancellationTokenSource abandoned = new();
		Task<InventoryListing> given = cache.ListDetailedAsync(abandoned.Token);
		TaskCompletionSource<string> refused = await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct);
		await abandoned.CancelAsync();
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => given);
		Task<InventoryListing> newer = cache.ListDetailedAsync(Ct);
		(await inner.NextReadAsync().AsTask().WaitAsync(_guard, Ct)).SetResult("sw-new");
		_ = await newer.WaitAsync(_guard, Ct);

		// Act
		await Task.Run(() => refused.SetException(new InventoryAuthenticationException()), Ct);

		// Assert
		Assert.Equal("sw-new", Assert.Single((await cache.ListDetailedAsync(Ct)).Entries).Name);
	}

	#endregion

	#region The contract of a source

	/// <summary>
	/// Gets the names of the scenarios that every inventory source has to pass.
	/// </summary>
	/// <value>The names.</value>
	public static TheoryData<string> SourceScenarios => [.. DeviceInventorySourceContractScenarios.All.Select(static scenario => scenario.Name)];

	/// <summary>
	/// Verifies that a cached source is an inventory source like any other.
	/// </summary>
	/// <param name="scenario">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has passed.</returns>
	[Theory]
	[MemberData(nameof(SourceScenarios))]
	public async Task SourceScenario_OnACachedSource_Passes(string scenario)
	{
		// Arrange
		await using CacheHarness harness = new();

		// Act and Assert
		await DeviceInventorySourceContractScenarios.Find(scenario).RunAsync(harness, Ct);
	}

	#endregion

	// A source that does not observe the token: each read waits until the test says which device it found.
	private sealed class DeafSource : IDeviceInventorySource
	{
		private readonly Channel<TaskCompletionSource<string>> _reads = Channel.CreateUnbounded<TaskCompletionSource<string>>();

		public string Name => "deaf";

		public ValueTask<TaskCompletionSource<string>> NextReadAsync() => _reads.Reader.ReadAsync(Ct);

		public async IAsyncEnumerable<DeviceInventoryEntry> ListAsync([EnumeratorCancellation] CancellationToken cancellationToken)
		{
			// The continuations run inside SetResult, which is what lets a test know that a read has been dealt with.
			TaskCompletionSource<string> read = new();
			Assert.True(_reads.Writer.TryWrite(read));
			yield return Entry(await read.Task.ConfigureAwait(false));
		}
	}

	private sealed class CacheHarness : IDeviceInventorySourceContractHarness
	{
		public DeviceInventorySourceContractCapabilities Capabilities { get; } = new() { CanFail = true };

		public IDeviceInventorySource Source { get; } = Cache(new StubInventorySource("inner", Entry("sw-a"), Entry("sw-b")), new ManualTimeProvider());

		public IReadOnlyList<DeviceInventoryEntry> Entries { get; } = [Entry("sw-a"), Entry("sw-b")];

		public IReadOnlyList<string> Sensitive { get; } = ["sw-a", "192.0.2.1"];

		public ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken) =>
			ValueTask.FromResult<IDeviceInventorySource>(Cache(new StubInventorySource("inner") { Fails = true }, new ManualTimeProvider()));

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}
}
