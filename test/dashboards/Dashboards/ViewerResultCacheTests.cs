// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards;

/// <summary>The cases of the per-viewer result cache.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ViewerResultCacheTests
{
	private readonly ManualTimeProvider _clock = new();
	private static readonly DataResult _ok = DataResult.Success([], [], Fixtures.Now);

	private ViewerResultCache Cache(string? viewer = "ann")
	{
		ViewerResultCache cache = new(_clock);
		cache.SetViewer(viewer);

		return cache;
	}

	/// <summary>Two scopes never see each other's entries.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-017")]
	public void Scopes_DoNotShareEntries()
	{
		ServiceCollection services = new();
		services.AddDashboards();
		using ServiceProvider provider = services.BuildServiceProvider(validateScopes: true);
		using IServiceScope first = provider.CreateScope();
		using IServiceScope second = provider.CreateScope();
		ViewerResultCache mine = first.ServiceProvider.GetRequiredService<ViewerResultCache>();
		ViewerResultCache theirs = second.ServiceProvider.GetRequiredService<ViewerResultCache>();
		mine.SetViewer("ann");
		theirs.SetViewer("bob");

		mine.Set("key", _ok, TimeSpan.FromMinutes(1));

		Assert.True(mine.TryGet("key", out _));
		Assert.False(theirs.TryGet("key", out _));
	}

	/// <summary>A change of viewer and a required sign-in clear the cache.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-017")]
	public void ChangedSignIn_ClearsTheCache()
	{
		ViewerResultCache cache = Cache();
		cache.Set("key", _ok, TimeSpan.FromMinutes(1));
		cache.SetViewer("ann");
		Assert.True(cache.TryGet("key", out _));

		cache.SetViewer("bob");
		Assert.False(cache.TryGet("key", out _));

		cache.Set("key", _ok, TimeSpan.FromMinutes(1));
		cache.Set("other", DataResult.Failure(DataStatus.SignInRequired, Fixtures.Now), TimeSpan.FromMinutes(1));
		Assert.False(cache.TryGet("key", out _));
	}

	/// <summary>Without a known viewer nothing is kept.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-017")]
	public void UnknownViewer_KeepsNothing()
	{
		ViewerResultCache cache = Cache(viewer: null);

		cache.Set("key", _ok, TimeSpan.FromMinutes(1));

		Assert.False(cache.TryGet("key", out _));
	}

	/// <summary>Only successful results are kept, for their lifetime, and no more than the cache holds.</summary>
	[Fact]
	[Trait("Case", "TC-ENGINE-023")]
	public async Task OnlyFreshSuccessfulResults_AreReturned()
	{
		ViewerResultCache cache = Cache();

		foreach (DataStatus status in Enum.GetValues<DataStatus>().Where(static status => status != DataStatus.Ok))
		{
			cache.Set(status.ToString(), DataResult.Failure(status, Fixtures.Now), TimeSpan.FromMinutes(1));
			Assert.False(cache.TryGet(status.ToString(), out _));
		}

		cache.Set("key", _ok, TimeSpan.FromMinutes(1));
		Assert.True(cache.TryGet("key", out DataResult? found));
		Assert.Same(_ok, found);
		await _clock.AdvanceAsync(TimeSpan.FromMinutes(1));
		Assert.False(cache.TryGet("key", out _));

		for (int index = 0; index <= ViewerResultCache.Capacity; index++)
		{
			cache.Set($"k{index}", _ok, TimeSpan.FromMinutes(1));
		}

		Assert.False(cache.TryGet("k0", out _));
		Assert.True(cache.TryGet($"k{ViewerResultCache.Capacity}", out _));
	}
}
