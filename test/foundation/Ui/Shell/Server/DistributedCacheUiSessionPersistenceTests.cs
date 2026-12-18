// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

using GoldBull.Ui.Shell.Server.Tokens;

using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace GoldBull.Ui.Shell.Server;

/// <summary>
/// The persistence in an <c>IDistributedCache</c> against the contract of every implementation, and what only it promises:
/// the stored value is encrypted, follows the key ring, expires with the sign-in and has an index of provider sessions.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class DistributedCacheUiSessionPersistenceTests : UiSessionPersistenceContractTests
{
	private const string ENTRY_PREFIX = "goldbull-ui-session:";
	private const string INDEX_PREFIX = "goldbull-ui-session-provider:";

	/// <inheritdoc/>
	internal override IUiSessionPersistence Create(TimeProvider clock)
		=> new DistributedCacheUiSessionPersistence(new RecordingCache(), new EphemeralDataProtectionProvider(), clock, NullLogger<DistributedCacheUiSessionPersistence>.Instance);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheStoredBytes_DoNotHoldTheTokensAsPlainText()
	{
		RecordingCache cache = new();
		DistributedCacheUiSessionPersistence persistence = Make(cache, new EphemeralDataProtectionProvider(), new SettableClock(Start));

		await persistence.SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		byte[] stored = cache.Raw(ENTRY_PREFIX + "a1")!;
		string text = Encoding.UTF8.GetString(stored);
		Assert.DoesNotContain("refresh-token-secret", text, StringComparison.Ordinal);
		Assert.DoesNotContain("access-orders", text, StringComparison.Ordinal);
		Assert.DoesNotContain("identity-token", text, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueWrittenUnderAnotherKeyRing_LoadsAsNull_AndIsNotAnError()
	{
		RecordingCache cache = new();
		SettableClock clock = new(Start);
		await Make(cache, new EphemeralDataProtectionProvider(), clock).SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);

		DistributedCacheUiSessionPersistence otherRing = Make(cache, new EphemeralDataProtectionProvider(), clock);

		Assert.Null(await otherRing.LoadAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AValueThatIsNotAProtectedSnapshot_LoadsAsNull()
	{
		RecordingCache cache = new();
		await cache.SetAsync(ENTRY_PREFIX + "junk", [1, 2, 3, 4], new DistributedCacheEntryOptions(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Null(await Make(cache, new EphemeralDataProtectionProvider(), new SettableClock(Start)).LoadAsync("junk", TestContext.Current.CancellationToken).ConfigureAwait(true));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheExpirationOfTheEntry_FollowsTheTimeOfTheSnapshot_OnEverySave()
	{
		RecordingCache cache = new();
		DistributedCacheUiSessionPersistence persistence = Make(cache, new EphemeralDataProtectionProvider(), new SettableClock(Start));

		await persistence.SaveAsync(Snapshot("a1") with { ExpiresAt = Start.AddMinutes(10) }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(Start.AddMinutes(10), cache.OptionsOf(ENTRY_PREFIX + "a1")!.AbsoluteExpiration);

		await persistence.SaveAsync(Snapshot("a1") with { ExpiresAt = Start.AddMinutes(25) }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(Start.AddMinutes(25), cache.OptionsOf(ENTRY_PREFIX + "a1")!.AbsoluteExpiration);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheIndexOfAProviderSession_IsCreatedUpdatedAndRemoved()
	{
		RecordingCache cache = new();
		DistributedCacheUiSessionPersistence persistence = Make(cache, new EphemeralDataProtectionProvider(), new SettableClock(Start));

		await persistence.SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string indexKey = Assert.Single(cache.Keys, static key => key.StartsWith(INDEX_PREFIX, StringComparison.Ordinal));
		Assert.Equal(["a1"], Ids(cache.Raw(indexKey)!));

		await persistence.SaveAsync(Snapshot("a2"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("a2"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["a1", "a2"], Ids(cache.Raw(indexKey)!).Order(StringComparer.Ordinal));

		await persistence.RemoveAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["a2"], Ids(cache.Raw(indexKey)!));

		await persistence.RemoveAsync("a2", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Null(cache.Raw(indexKey));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStaleIdInTheIndex_IsDroppedWhenItIsFound()
	{
		RecordingCache cache = new();
		SettableClock clock = new(Start);
		DistributedCacheUiSessionPersistence persistence = Make(cache, new EphemeralDataProtectionProvider(), clock);
		await persistence.SaveAsync(Snapshot("a1") with { ExpiresAt = Start.AddMinutes(5) }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("a2"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		clock.Advance(TimeSpan.FromMinutes(6));

		IReadOnlyList<string> found = await persistence.FindByProviderSessionAsync("https://identity.test", "sid-1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(["a2"], found);
		string indexKey = Assert.Single(cache.Keys, static key => key.StartsWith(INDEX_PREFIX, StringComparison.Ordinal));
		Assert.Equal(["a2"], Ids(cache.Raw(indexKey)!));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheIndex_LivesAsLongAsItsLongestSignIn()
	{
		RecordingCache cache = new();
		SettableClock clock = new(Start);
		DistributedCacheUiSessionPersistence persistence = Make(cache, new EphemeralDataProtectionProvider(), clock);
		await persistence.SaveAsync(Snapshot("a1") with { ExpiresAt = Start.AddMinutes(25) }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		await persistence.SaveAsync(Snapshot("a2") with { ExpiresAt = Start.AddMinutes(5) }, TestContext.Current.CancellationToken).ConfigureAwait(true);
		string indexKey = Assert.Single(cache.Keys, static key => key.StartsWith(INDEX_PREFIX, StringComparison.Ordinal));

		Assert.Equal(Start.AddMinutes(25), cache.OptionsOf(indexKey)!.AbsoluteExpiration);

		await persistence.RemoveAsync("a1", TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(Start.AddMinutes(5), cache.OptionsOf(indexKey)!.AbsoluteExpiration);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnUnreadableIndex_IsAFailedLookup_NotAnEmptyOne()
	{
		RecordingCache cache = new();
		DistributedCacheUiSessionPersistence persistence = Make(cache, new EphemeralDataProtectionProvider(), new SettableClock(Start));
		await persistence.SaveAsync(Snapshot("a1"), TestContext.Current.CancellationToken).ConfigureAwait(true);
		string indexKey = Assert.Single(cache.Keys, static key => key.StartsWith(INDEX_PREFIX, StringComparison.Ordinal));
		await cache.SetAsync(indexKey, [1, 2, 3], new DistributedCacheEntryOptions(), TestContext.Current.CancellationToken).ConfigureAwait(true);

		_ = await Assert.ThrowsAsync<InvalidDataException>(
			() => persistence.FindByProviderSessionAsync("https://identity.test", "sid-1", TestContext.Current.CancellationToken)).ConfigureAwait(true);
	}

	private static DistributedCacheUiSessionPersistence Make(IDistributedCache cache, IDataProtectionProvider provider, TimeProvider clock)
		=> new(cache, provider, clock, NullLogger<DistributedCacheUiSessionPersistence>.Instance);

	private static string[] Ids(byte[] index) => [.. System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, DateTimeOffset>>(index)!.Keys];

	/// <summary>A memory cache that remembers what it was given, to look at the bytes and the options.</summary>
	private sealed class RecordingCache : IDistributedCache
	{
		private readonly MemoryDistributedCache _inner = new(Options.Create(new MemoryDistributedCacheOptions()));
		private readonly ConcurrentDictionary<string, (byte[] Value, DistributedCacheEntryOptions Options)> _written = new(StringComparer.Ordinal);

		public IReadOnlyCollection<string> Keys => [.. _written.Keys];

		public byte[]? Raw(string key) => _written.TryGetValue(key, out (byte[] Value, DistributedCacheEntryOptions Options) entry) ? entry.Value : null;

		public DistributedCacheEntryOptions? OptionsOf(string key) => _written.TryGetValue(key, out (byte[] Value, DistributedCacheEntryOptions Options) entry) ? entry.Options : null;

		public byte[]? Get(string key) => _inner.Get(key);

		public Task<byte[]?> GetAsync(string key, CancellationToken token = default) => _inner.GetAsync(key, token);

		public void Set(string key, byte[] value, DistributedCacheEntryOptions options) => SetAsync(key, value, options).GetAwaiter().GetResult();

		public async Task SetAsync(string key, byte[] value, DistributedCacheEntryOptions options, CancellationToken token = default)
		{
			_written[key] = (value, options);
			await _inner.SetAsync(key, value, options, token).ConfigureAwait(false);
		}

		public void Refresh(string key) => _inner.Refresh(key);

		public Task RefreshAsync(string key, CancellationToken token = default) => _inner.RefreshAsync(key, token);

		public void Remove(string key) => RemoveAsync(key).GetAwaiter().GetResult();

		public async Task RemoveAsync(string key, CancellationToken token = default)
		{
			_written.TryRemove(key, out _);
			await _inner.RemoveAsync(key, token).ConfigureAwait(false);
		}
	}
}
