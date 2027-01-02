// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Claims;

using GoldBull.Ui.Components;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.JSInterop;

namespace GoldBull.Dashboards.Ui.Pages;

/// <summary>Shows a dashboard and refreshes its widgets with the rights of the viewer.</summary>
/// <remarks>Nothing is read while prerendering. One scheduler drives the refresh, and a hidden tab pauses it.</remarks>
public sealed partial class DashboardView : IAsyncDisposable
{
	private const string VISIBILITY_SCRIPT = "./_content/GoldBull.Ui/ui.js";

	private readonly CancellationTokenSource _lifetime = new();
	private Guid _loaded;
	private bool _interactive;
	private bool _visible = true;
	private bool _disposed;
	private Dashboard? _dashboard;
	private DashboardStatus? _status;
	private string _range = string.Empty;
	private string? _scope;
	private IReadOnlyList<DataScope> _scopes = [];
	private int _refreshSeconds;
	private TimeSpan _floor;
	private DateTimeOffset? _lastUpdated;
	private Dictionary<string, DataResult> _results = new(StringComparer.Ordinal);
	private Dictionary<string, string> _problems = new(StringComparer.Ordinal);
	private AuthenticationStateProvider? _authentication;
	private RefreshScheduler? _scheduler;
	private CancellationTokenSource? _loop;
	private DotNetObjectReference<DashboardView>? _self;
	private IJSObjectReference? _script;
	private IJSObjectReference? _watcher;

	/// <summary>Gets or sets the dashboard from the route.</summary>
	/// <value>The dashboard from the route.</value>
	[Parameter]
	public Guid Id { get; set; }

	[Inject]
	private IServiceProvider Services { get; set; } = null!;

	[Inject]
	private IEnumerable<IDataSource> Sources { get; set; } = null!;

	[Inject]
	private QueryPlanner Planner { get; set; } = null!;

	[Inject]
	private ViewerResultCache Cache { get; set; } = null!;

	[Inject]
	private TimeProvider Clock { get; set; } = null!;

	[Inject]
	private IJSRuntime Script { get; set; } = null!;

	// Resolved on use: a page that only prerenders needs none of it.
	private IDashboardCatalog Catalog => Services.GetRequiredService<IDashboardCatalog>();

	private ViewStateKind Kind => _status switch
	{
		null => ViewStateKind.Loading,
		DashboardStatus.NotFound => ViewStateKind.NotFound,
		DashboardStatus.SignInRequired => ViewStateKind.SignInRequired,
		_ => ViewStateKind.Error,
	};

	/// <summary>Records that the browser tab was hidden or shown. The script of the component kit calls it.</summary>
	/// <param name="visible">Whether the tab is shown.</param>
	/// <returns>A <see cref="Task"/> representing the asynchronous operation.</returns>
	[JSInvokable]
	public Task SetVisibilityAsync(bool visible)
	{
		_visible = visible;

		if (visible)
		{
			_scheduler?.Resume();
		}
		else
		{
			_scheduler?.Pause();
		}

		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		// Kept from the first interactive render: after prerendering the scope is closed before the page is disposed.
		if (_authentication is not null)
		{
			_authentication.AuthenticationStateChanged -= OnAuthenticationChanged;
		}

		StopRefreshing();
		await _lifetime.CancelAsync().ConfigureAwait(false);
		_lifetime.Dispose();

		try
		{
			if (_watcher is not null)
			{
				await _watcher.InvokeVoidAsync("dispose").ConfigureAwait(false);
				await _watcher.DisposeAsync().ConfigureAwait(false);
			}

			if (_script is not null)
			{
				await _script.DisposeAsync().ConfigureAwait(false);
			}
		}
		catch (JSDisconnectedException)
		{
		}

		_self?.Dispose();
		GC.SuppressFinalize(this);
	}

	/// <inheritdoc/>
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		if (!firstRender)
		{
			return;
		}

		_interactive = true;

		_authentication = Services.GetService<AuthenticationStateProvider>();
		if (_authentication is not null)
		{
			_authentication.AuthenticationStateChanged += OnAuthenticationChanged;
		}

		await WatchVisibilityAsync().ConfigureAwait(true);
		await LoadAsync().ConfigureAwait(true);
	}

	/// <inheritdoc/>
	protected override Task OnParametersSetAsync() => _interactive && Id != _loaded ? LoadAsync() : Task.CompletedTask;

	private async Task WatchVisibilityAsync()
	{
		try
		{
			_self = DotNetObjectReference.Create(this);
			_script = await Script.InvokeAsync<IJSObjectReference>("import", _lifetime.Token, VISIBILITY_SCRIPT).ConfigureAwait(true);
			_watcher = await _script.InvokeAsync<IJSObjectReference>("watchVisibility", _lifetime.Token, _self).ConfigureAwait(true);
		}
		catch (JSException)
		{
			// Without the script a hidden tab keeps refreshing.
		}
	}

	private async Task LoadAsync()
	{
		if (_disposed)
		{
			return;
		}

		CancellationToken cancellationToken = _lifetime.Token;
		Guid id = Id;
		_loaded = id;
		StopRefreshing();
		_dashboard = null;
		_status = null;
		_scope = null;
		_lastUpdated = null;
		ClearResults();
		StateHasChanged();

		Cache.SetViewer(await ViewerAsync().ConfigureAwait(true));
		DashboardResult<Dashboard> result = await Catalog.GetAsync(id, cancellationToken).ConfigureAwait(true);
		IReadOnlyList<DataScope> scopes = result.Value is null ? [] : await ScopesAsync(result.Value.Definition, cancellationToken).ConfigureAwait(true);

		if (id != Id || _disposed)
		{
			return;
		}

		_status = result.Status;
		_dashboard = result.Value;
		_scopes = scopes;

		if (_dashboard is not null)
		{
			_range = _dashboard.Definition.TimeRange.Last;
			_refreshSeconds = _dashboard.Definition.RefreshSeconds;
			StartRefreshing();
		}

		StateHasChanged();
	}

	// Null, and so nothing is cached, where the user cannot be told apart from another one.
	private async Task<string?> ViewerAsync()
	{
		if (Services.GetService<AuthenticationStateProvider>() is not { } authentication)
		{
			return null;
		}

		ClaimsPrincipal user = (await authentication.GetAuthenticationStateAsync().ConfigureAwait(true)).User;
		string? subject = user.FindFirst("sub")?.Value ?? user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? user.Identity?.Name;

		return subject is null ? null : string.Join('\n', user.Identity?.AuthenticationType, user.FindFirst("iss")?.Value, subject);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A data source is a plugin; one that fails offers no scope to pick.")]
	private async Task<IReadOnlyList<DataScope>> ScopesAsync(DashboardDefinition definition, CancellationToken cancellationToken)
	{
		HashSet<string> open = [.. definition.Widgets.Where(static widget => widget.Data is { Scope: null }).Select(static widget => widget.Data!.Source)];
		List<DataScope> scopes = [];

		foreach (IDataSource source in Sources.Where(source => open.Contains(source.Id)))
		{
			try
			{
				scopes.AddRange(await source.ListScopesAsync(cancellationToken).ConfigureAwait(true));
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
			}
		}

		return [.. scopes.DistinctBy(static scope => scope.Id, StringComparer.Ordinal)];
	}

	private void ChangeRange(string range)
	{
		_range = range;
		ClearResults();
		StartRefreshing();
	}

	private void ChangeScope(string? scope)
	{
		_scope = scope;
		ClearResults();
		StartRefreshing();
	}

	private void ChangeRefresh(int seconds)
	{
		_refreshSeconds = seconds;
		StartRefreshing();
	}

	private void RefreshNow()
	{
		Cache.Clear();
		StartRefreshing();
	}

	private void ClearResults()
	{
		_results = new(StringComparer.Ordinal);
		_problems = new(StringComparer.Ordinal);
	}

	private void StopRefreshing()
	{
		_loop?.Cancel();
		_loop?.Dispose();
		_loop = null;
		_scheduler?.Dispose();
		_scheduler = null;
	}

	// Every change of what is shown ends the running loop and starts one for the new choice.
	private void StartRefreshing()
	{
		StopRefreshing();

		if (_dashboard is null || _disposed)
		{
			return;
		}

		_loop = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
		_scheduler = new RefreshScheduler(Clock);

		if (!_visible)
		{
			_scheduler.Pause();
		}

		DashboardDefinition definition = _dashboard.Definition with { TimeRange = new DashboardTimeRange { Last = _range } };
		_ = RefreshLoopAsync(_scheduler, definition, _scope, _refreshSeconds, _loop.Token);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Handed to the renderer, which reports it as it does an exception of a component.")]
	private async Task RefreshLoopAsync(RefreshScheduler scheduler, DashboardDefinition definition, string? scope, int refreshSeconds, CancellationToken cancellationToken)
	{
		try
		{
			Dictionary<(string Source, string? Scope), DataCatalog> catalogs = [];
			await LoadCatalogsAsync(catalogs, definition, scope, cancellationToken).ConfigureAwait(true);
			TimeSpan floor = Floor(catalogs, definition, scope);
			await InvokeAsync(() =>
			{
				if (!cancellationToken.IsCancellationRequested)
				{
					_floor = floor;
					StateHasChanged();
				}
			}).ConfigureAwait(true);

			TimeSpan requested = TimeSpan.FromSeconds(refreshSeconds);
			TimeSpan interval = refreshSeconds <= 0 ? TimeSpan.Zero : requested > floor ? requested : floor;

			await scheduler.RunPeriodicAsync(interval, token => RefreshAsync(scheduler, catalogs, definition, scope, token), cancellationToken).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
		}
		catch (ObjectDisposedException) when (cancellationToken.IsCancellationRequested)
		{
		}
		catch (Exception exception)
		{
			await DispatchExceptionAsync(exception).ConfigureAwait(true);
		}
	}

	// The longest of the shortest intervals of the datasets the widgets read, so that no widget is asked sooner than allowed.
	private static TimeSpan Floor(Dictionary<(string Source, string? Scope), DataCatalog> catalogs, DashboardDefinition definition, string? scope)
		=> definition.Widgets
			.Select(widget => widget.Data is { } data && catalogs.TryGetValue((data.Source, data.Scope ?? scope), out DataCatalog? catalog)
				? catalog.Datasets.FirstOrDefault(dataset => string.Equals(dataset.Id, data.Dataset, StringComparison.Ordinal))?.MinimumRefreshInterval
				: null)
			.Max() ?? TimeSpan.Zero;

	// Catalogs that answered are kept; one that did not is asked again with the next refresh.
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A data source is a plugin; its failure is the state of its widgets.")]
	private async Task LoadCatalogsAsync(Dictionary<(string Source, string? Scope), DataCatalog> catalogs, DashboardDefinition definition, string? scope, CancellationToken cancellationToken)
	{
		foreach ((string Source, string? Scope) key in definition.Widgets.Where(static widget => widget.Data is not null).Select(widget => (widget.Data!.Source, widget.Data.Scope ?? scope)).Distinct())
		{
			if ((catalogs.TryGetValue(key, out DataCatalog? known) && known.Status == DataStatus.Ok)
				|| Sources.FirstOrDefault(source => string.Equals(source.Id, key.Source, StringComparison.Ordinal)) is not { } source)
			{
				continue;
			}

			try
			{
				catalogs[key] = await source.GetCatalogAsync(key.Scope, cancellationToken).ConfigureAwait(true);
			}
			catch (Exception) when (!cancellationToken.IsCancellationRequested)
			{
				catalogs[key] = new DataCatalog { Status = DataStatus.Failed };
			}
		}
	}

	private async Task<IReadOnlyList<DataResult>> RefreshAsync(
		RefreshScheduler scheduler,
		Dictionary<(string Source, string? Scope), DataCatalog> catalogs,
		DashboardDefinition definition,
		string? scope,
		CancellationToken cancellationToken)
	{
		await LoadCatalogsAsync(catalogs, definition, scope, cancellationToken).ConfigureAwait(true);

		DateTimeOffset now = Clock.GetUtcNow();
		QueryPlan plan = Planner.Plan(definition, (source, chosen) => catalogs.GetValueOrDefault((source, chosen)), scope, now);
		IReadOnlyList<DataResult> answers = await scheduler.RunAsync([.. plan.Queries.Select(Read)], cancellationToken).ConfigureAwait(true);

		Dictionary<string, DataResult> results = new(StringComparer.Ordinal);
		Dictionary<string, string> problems = new(StringComparer.Ordinal);
		List<DataResult> all = [.. answers];

		for (int index = 0; index < plan.Queries.Count; index++)
		{
			foreach (string widget in plan.Queries[index].WidgetIds)
			{
				results[widget] = answers[index];
			}
		}

		foreach (DashboardWidget widget in definition.Widgets)
		{
			if (widget.Data is not { } data || !plan.Rejected.TryGetValue(widget.Id, out IReadOnlyList<string>? reasons))
			{
				continue;
			}

			if (catalogs.TryGetValue((data.Source, data.Scope ?? scope), out DataCatalog? catalog) && catalog.Status != DataStatus.Ok)
			{
				results[widget.Id] = DataResult.Failure(catalog.Status, now);
				all.Add(results[widget.Id]);
			}
			else
			{
				problems[widget.Id] = string.Join(' ', reasons);
			}
		}

		await InvokeAsync(() =>
		{
			if (cancellationToken.IsCancellationRequested)
			{
				return;
			}

			_results = results;
			_problems = problems;
			_lastUpdated = answers.Where(static answer => answer.Status == DataStatus.Ok).Select(static answer => (DateTimeOffset?)answer.AsOf).Max() ?? _lastUpdated;
			StateHasChanged();
		}).ConfigureAwait(true);

		return all;
	}

	private Func<CancellationToken, ValueTask<DataResult>> Read(PlannedQuery planned) => async cancellationToken =>
	{
		if (Cache.TryGet(planned.Key, out DataResult? cached))
		{
			return cached;
		}

		IDataSource source = Sources.First(candidate => string.Equals(candidate.Id, planned.Source, StringComparison.Ordinal));
		DataResult result = await source.QueryAsync(planned.Query, cancellationToken).ConfigureAwait(true);
		cancellationToken.ThrowIfCancellationRequested();
		Cache.Set(planned.Key, result, planned.RefreshInterval);

		return result;
	};

	private void OnAuthenticationChanged(Task<AuthenticationState> state) => _ = ReloadAsync();

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Handed to the renderer, which reports it as it does an exception of a component.")]
	private async Task ReloadAsync()
	{
		try
		{
			await InvokeAsync(() =>
			{
				Cache.Clear();
				return LoadAsync();
			}).ConfigureAwait(true);
		}
		catch (OperationCanceledException)
		{
		}
		catch (Exception exception)
		{
			await DispatchExceptionAsync(exception).ConfigureAwait(true);
		}
	}
}
