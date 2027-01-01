// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Globalization;

using GoldBull.Dashboards.Ui.Components;
using GoldBull.Ui.Components;

using Lumeo;
using Lumeo.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Dashboards.Ui.Pages;

/// <summary>Edits a working copy of a dashboard with buttons and forms. Nothing is stored before the user saves.</summary>
public sealed partial class DashboardEdit : IDisposable
{
	private static readonly string[] _ranges = ["PT1H", "PT24H", "P7D", "P30D", "P90D"];
	private static readonly int[] _intervals = [0, 30, 60, 300, 900];

	private readonly CancellationTokenSource _lifetime = new();
	private readonly Dictionary<string, WidgetActions> _actions = new(StringComparer.Ordinal);
	private Guid? _loaded;
	private bool _interactive;
	private DashboardDraft? _draft;
	private DashboardStatus? _status;
	private DashboardWidget? _editing;
	private string _announcement = string.Empty;
	private (string Widget, string Action)? _focus;
	private bool _focusAdd;
	private ElementReference _addButton;
	private bool _saving;
	private bool _leaving;
	private bool _conflict;
	private IReadOnlyList<string> _problems = [];

	/// <summary>Gets or sets the dashboard from the route; empty on the route of a new one.</summary>
	/// <value>The dashboard from the route; empty on the route of a new one.</value>
	[Parameter]
	public Guid Id { get; set; }

	[Inject]
	private IServiceProvider Services { get; set; } = null!;

	[Inject]
	private NavigationManager Navigation { get; set; } = null!;

	[Inject]
	private IOverlayService Overlays { get; set; } = null!;

	private IDashboardCatalog Catalog => Services.GetRequiredService<IDashboardCatalog>();

	private bool IsNew => Id == Guid.Empty;

	private ViewStateKind Kind => _status switch
	{
		null => ViewStateKind.Loading,
		DashboardStatus.NotFound => ViewStateKind.NotFound,
		DashboardStatus.SignInRequired => ViewStateKind.SignInRequired,
		_ => ViewStateKind.Error,
	};

	private IEnumerable<string> Ranges => _draft is null || _ranges.Contains(_draft.Definition.TimeRange.Last) ? _ranges : [.. _ranges, _draft.Definition.TimeRange.Last];

	private IEnumerable<int> Intervals => _draft is null || _intervals.Contains(_draft.Definition.RefreshSeconds) ? _intervals : [.. _intervals, _draft.Definition.RefreshSeconds];

	/// <inheritdoc/>
	public void Dispose()
	{
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	// Read here, so that prerendering reads nothing and no draft is made that a second render would drop.
	/// <inheritdoc/>
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		if (firstRender)
		{
			_interactive = true;
			await LoadAsync().ConfigureAwait(true);
			return;
		}

		if (_focusAdd)
		{
			_focusAdd = false;
			await _addButton.FocusAsync().ConfigureAwait(true);
		}
		else if (_focus is { } focus && _actions.TryGetValue(focus.Widget, out WidgetActions? actions))
		{
			_focus = null;
			await actions.FocusAsync(focus.Action).ConfigureAwait(true);
		}
	}

	/// <inheritdoc/>
	protected override Task OnParametersSetAsync() => _interactive && Id != _loaded ? LoadAsync() : Task.CompletedTask;

	private async Task LoadAsync()
	{
		Guid id = Id;
		_loaded = id;
		_draft = null;
		_status = null;
		_editing = null;
		_conflict = false;
		_leaving = false;
		_problems = [];
		_announcement = string.Empty;

		if (id == Guid.Empty)
		{
			_draft = new DashboardDraft(
				new DashboardDefinition { SchemaVersion = DashboardDefinition.CURRENT_SCHEMA_VERSION, Title = "New dashboard" },
				version: 0);
			StateHasChanged();
			return;
		}

		StateHasChanged();
		DashboardResult<Dashboard> result = await Catalog.GetAsync(id, _lifetime.Token).ConfigureAwait(true);

		if (id != Id)
		{
			return;
		}

		_status = result.Status;

		if (result.Value is { } dashboard)
		{
			if (dashboard.IsReadOnly || (!dashboard.Summary.IsOwner && dashboard.Summary.Permission != DashboardPermission.Edit))
			{
				Navigation.NavigateTo($"dashboards/{id}", replace: true);
				return;
			}

			_draft = new DashboardDraft(dashboard.Definition, dashboard.Summary.Version);
		}

		StateHasChanged();
	}

	private void AddWidget()
	{
		if (_draft is { CanAdd: true })
		{
			_editing = new DashboardWidget { Id = string.Empty, Kind = DashboardWidgetKinds.TABLE, Width = 6 };
		}
	}

	private void CancelWidget()
	{
		if (_editing is { Id.Length: > 0 } widget)
		{
			_focus = (widget.Id, WidgetActions.CONFIGURE);
		}
		else
		{
			_focusAdd = true;
		}

		_editing = null;
	}

	private void Apply(DashboardWidget widget)
	{
		if (_draft is null)
		{
			return;
		}

		string id = widget.Id;

		if (id.Length == 0)
		{
			id = _draft.Add(widget);
			_announcement = $"Added {NameOf(widget)}.";
		}
		else
		{
			_draft.Replace(widget);
			_announcement = $"Changed {NameOf(widget)}.";
		}

		_editing = null;
		_focus = (id, WidgetActions.CONFIGURE);
	}

	private async Task ActAsync(DashboardWidget widget, string action)
	{
		if (_draft is not { } draft)
		{
			return;
		}

		string name = NameOf(widget);

		switch (action)
		{
			case WidgetActions.EARLIER or WidgetActions.LATER when draft.Move(widget.Id, action == WidgetActions.EARLIER ? -1 : 1):
				_announcement = $"Moved {name} to position {Text(IndexOf(Current(widget.Id)) + 1)} of {Text(draft.Definition.Widgets.Count)}.";
				break;
			case WidgetActions.NARROWER or WidgetActions.WIDER when draft.Resize(widget.Id, action == WidgetActions.NARROWER ? -1 : 1):
				_announcement = $"{name} is now {Text(Current(widget.Id).Width)} of 12 columns wide.";
				break;
			case WidgetActions.SHORTER or WidgetActions.TALLER when draft.ChangeHeight(widget.Id, action == WidgetActions.SHORTER ? -1 : 1):
				_announcement = $"{name} is now {Current(widget.Id).Height}.";
				break;
			case WidgetActions.CONFIGURE:
				_editing = Current(widget.Id);
				return;
			case WidgetActions.DUPLICATE when draft.Duplicate(widget.Id) is { } copy:
				_announcement = $"Duplicated {name}.";
				_focus = (copy, WidgetActions.CONFIGURE);
				return;
			case WidgetActions.REMOVE:
				await RemoveAsync(widget, name).ConfigureAwait(true);
				return;
			default:
				return;
		}

		_focus = (widget.Id, action);
	}

	private async Task RemoveAsync(DashboardWidget widget, string name)
	{
		if (!await ConfirmAsync("Remove widget", $"Remove {name} from the dashboard?", "Remove").ConfigureAwait(true) || _draft is null)
		{
			return;
		}

		int index = IndexOf(widget);

		if (!_draft.Remove(widget.Id))
		{
			return;
		}

		_actions.Remove(widget.Id);
		_editing = _editing?.Id == widget.Id ? null : _editing;
		_announcement = $"Removed {name}.";

		if (_draft.Definition.Widgets.Count == 0)
		{
			_focusAdd = true;
		}
		else
		{
			_focus = (_draft.Definition.Widgets[Math.Clamp(index, 0, _draft.Definition.Widgets.Count - 1)].Id, WidgetActions.CONFIGURE);
		}
	}

	private Task SaveAsync()
	{
		if (_draft is not { } draft)
		{
			return Task.CompletedTask;
		}

		Guid id = Id;

		return StoreAsync(() => id == Guid.Empty
			? Catalog.CreateAsync(draft.Definition, _lifetime.Token)
			: Catalog.UpdateAsync(id, draft.Version, draft.Definition, _lifetime.Token));
	}

	private Task SaveCopyAsync() => _draft is not { } draft
		? Task.CompletedTask
		: StoreAsync(() => Catalog.CreateAsync(draft.Definition with { Title = DashboardCommands.CopyTitle(draft.Definition.Title) }, _lifetime.Token));

	private async Task StoreAsync(Func<Task<DashboardResult<Dashboard>>> store)
	{
		if (_saving)
		{
			return;
		}

		_saving = true;
		_problems = [];

		try
		{
			DashboardResult<Dashboard> result = await store().ConfigureAwait(true);

			if (result.Value is { } saved)
			{
				_leaving = true;
				Navigation.NavigateTo($"dashboards/{saved.Summary.Id}");
				return;
			}

			_conflict = result.Status == DashboardStatus.Conflict;
			_problems = result.Status switch
			{
				DashboardStatus.Conflict => [],
				DashboardStatus.Invalid => result.Errors,
				DashboardStatus.SignInRequired => ["Your session has ended. Sign in again in another tab, then save."],
				DashboardStatus.NotFound => [IsNew ? "You may not create dashboards." : "The dashboard no longer exists, or you may no longer change it."],
				_ => ["The dashboard could not be saved."],
			};
		}
		finally
		{
			_saving = false;
		}
	}

	private async Task DiscardAsync()
	{
		if (_draft is { IsDirty: true } && !await ConfirmAsync("Discard changes", "Discard your unsaved changes?", "Discard").ConfigureAwait(true))
		{
			return;
		}

		_leaving = true;
		Navigation.NavigateTo(IsNew ? "dashboards" : $"dashboards/{Id}");
	}

	private async Task ConfirmLeaveAsync(LocationChangingContext context)
	{
		if (!_leaving && _draft is { IsDirty: true }
			&& !await ConfirmAsync("Leave the page", "You have unsaved changes. Leave and lose them?", "Leave").ConfigureAwait(true))
		{
			context.PreventNavigation();
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A question that cannot be asked keeps the draft as it is.")]
	private async Task<bool> ConfirmAsync(string title, string message, string confirm)
	{
		try
		{
			(bool confirmed, _) = await ConfirmDialog.AskAsync(Overlays, title, message, confirm, UiTone.Error, cancellationToken: _lifetime.Token).ConfigureAwait(true);

			return confirmed;
		}
		catch (Exception)
		{
			return false;
		}
	}

	private DashboardWidget Current(string id) => _draft!.Definition.Widgets.First(widget => widget.Id == id);

	private int IndexOf(DashboardWidget widget)
	{
		IReadOnlyList<DashboardWidget> widgets = _draft!.Definition.Widgets;

		for (int index = 0; index < widgets.Count; index++)
		{
			if (widgets[index].Id == widget.Id)
			{
				return index;
			}
		}

		return -1;
	}

	private static string NameOf(DashboardWidget widget) => string.IsNullOrWhiteSpace(widget.Title) ? "Untitled widget" : widget.Title;

	private static string Summary(DashboardWidget widget) => widget.Data is { } data ? $"{widget.Kind} of {data.Source} / {data.Dataset}" : widget.Kind;

	private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}
