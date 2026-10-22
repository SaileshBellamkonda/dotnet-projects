// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Store;

/// <summary>
/// Proves <see cref="AutomationRuleCache"/> never lets a list that was loaded before an invalidation overwrite it,
/// and measures expiry against the clock it is given.
/// </summary>
/// <remarks>
/// No database is involved: the loader is a delegate the test controls, so the interleavings (a mutation landing
/// while a read is still loading) and the passage of time are exact.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class AutomationRuleCacheTests
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetOrLoadAsync_ServesTheCachedListUntilItIsInvalidated()
	{
		AutomationRuleCache cache = new(new ManualTimeProvider());
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IReadOnlyList<AutomationRule> first = new List<AutomationRule>();
		IReadOnlyList<AutomationRule> second = new List<AutomationRule>();
		int loads = 0;

		IReadOnlyList<AutomationRule> loadedFirst = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref loads, first)), cancellationToken).ConfigureAwait(true);
		IReadOnlyList<AutomationRule> servedFromCache = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref loads, second)), cancellationToken).ConfigureAwait(true);
		cache.Invalidate();
		IReadOnlyList<AutomationRule> reloaded = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref loads, second)), cancellationToken).ConfigureAwait(true);

		Assert.Same(first, loadedFirst);
		Assert.Same(first, servedFromCache);
		Assert.Same(second, reloaded);
		Assert.Equal(2, loads);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Invalidate_WhileALoadIsInFlight_IsNotOverwrittenByTheStaleResult()
	{
		AutomationRuleCache cache = new(new ManualTimeProvider());
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IReadOnlyList<AutomationRule> stale = new List<AutomationRule>();
		IReadOnlyList<AutomationRule> fresh = new List<AutomationRule>();
		TaskCompletionSource<IReadOnlyList<AutomationRule>> slowLoad = new(TaskCreationOptions.RunContinuationsAsynchronously);
		int freshLoads = 0;

		Task<IReadOnlyList<AutomationRule>> inFlight = cache.GetOrLoadAsync(_ => slowLoad.Task, cancellationToken);
		cache.Invalidate();
		slowLoad.SetResult(stale);
		IReadOnlyList<AutomationRule> inFlightResult = await inFlight.ConfigureAwait(true);
		IReadOnlyList<AutomationRule> afterwards = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref freshLoads, fresh)), cancellationToken).ConfigureAwait(true);

		Assert.Same(stale, inFlightResult);
		Assert.Equal(1, freshLoads);
		Assert.Same(fresh, afterwards);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetOrLoadAsync_ReloadsOnceTheTimeToLiveHasPassedOnTheGivenClock()
	{
		ManualTimeProvider clock = new();
		AutomationRuleCache cache = new(clock);
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		IReadOnlyList<AutomationRule> list = new List<AutomationRule>();
		int loads = 0;

		_ = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref loads, list)), cancellationToken).ConfigureAwait(true);
		clock.Advance(AutomationRuleCache.TimeToLive - TimeSpan.FromMinutes(1));
		_ = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref loads, list)), cancellationToken).ConfigureAwait(true);
		int loadsJustBeforeExpiry = loads;
		clock.Advance(TimeSpan.FromMinutes(2));
		_ = await cache.GetOrLoadAsync(_ => Task.FromResult(CountedLoad(ref loads, list)), cancellationToken).ConfigureAwait(true);

		Assert.Equal(1, loadsJustBeforeExpiry);
		Assert.Equal(2, loads);
	}

	private static IReadOnlyList<AutomationRule> CountedLoad(ref int loads, IReadOnlyList<AutomationRule> result)
	{
		loads++;
		return result;
	}

	/// <summary>
	/// A clock that only moves when the test advances it.
	/// </summary>
	private sealed class ManualTimeProvider : TimeProvider
	{
		private DateTimeOffset _utcNow = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

		public override DateTimeOffset GetUtcNow() => _utcNow;

		public void Advance(TimeSpan by) => _utcNow += by;
	}
}
