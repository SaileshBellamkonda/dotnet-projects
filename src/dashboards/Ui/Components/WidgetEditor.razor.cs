// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using System.Text.Json.Nodes;

using GoldBull.DataSources;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Dashboards.Ui.Components;

/// <summary>Builds or changes one widget from what the data sources declare, with a preview.</summary>
public sealed partial class WidgetEditor : IDisposable
{
	private const string TEXT = "@text";

	private readonly string _headingId = $"dash-editor-{Guid.NewGuid():N}";
	private readonly CancellationTokenSource _lifetime = new();
	private readonly Dictionary<string, object> _filters = new(StringComparer.Ordinal);
	private readonly HashSet<string> _groupBy = new(StringComparer.Ordinal);
	private readonly HashSet<string> _measures = new(StringComparer.Ordinal);
	private ElementReference _section;
	private string _source = TEXT;
	private string? _scope;
	private IReadOnlyList<DataScope> _scopes = [];
	private DataCatalog? _catalog;
	private string _dataset = string.Empty;
	private string _kind = string.Empty;
	private string _title = string.Empty;
	private string _text = string.Empty;
	private int _width = 6;
	private string _height = "medium";
	private IReadOnlyList<string> _problems = [];
	private DashboardWidget? _preview;
	private DataResult? _answer;

	/// <summary>Gets or sets the widget to change; one with an empty id is new.</summary>
	/// <value>The widget to change; one with an empty id is new.</value>
	[Parameter]
	[EditorRequired]
	public required DashboardWidget Widget { get; set; }

	/// <summary>Gets or sets the definition the widget belongs to.</summary>
	/// <value>The definition the widget belongs to.</value>
	[Parameter]
	[EditorRequired]
	public required DashboardDefinition Definition { get; set; }

	/// <summary>Gets or sets what receives the widget once it passes the checks.</summary>
	/// <value>What receives the widget once it passes the checks.</value>
	[Parameter]
	public EventCallback<DashboardWidget> OnApply { get; set; }

	/// <summary>Gets or sets what leaving without applying does.</summary>
	/// <value>What leaving without applying does.</value>
	[Parameter]
	public EventCallback OnCancel { get; set; }

	[Inject]
	private IEnumerable<IDataSource> Sources { get; set; } = null!;

	[Inject]
	private DefinitionValidator Validator { get; set; } = null!;

	[Inject]
	private QueryPlanner Planner { get; set; } = null!;

	[Inject]
	private TimeProvider Clock { get; set; } = null!;

	private IReadOnlyList<DatasetDescriptor> Datasets => _catalog?.Datasets ?? [];

	private DatasetDescriptor? Dataset => Datasets.FirstOrDefault(candidate => string.Equals(candidate.Id, _dataset, StringComparison.Ordinal));

	private IDataSource? Source => Sources.FirstOrDefault(candidate => string.Equals(candidate.Id, _source, StringComparison.Ordinal));

	/// <inheritdoc/>
	public void Dispose()
	{
		_lifetime.Cancel();
		_lifetime.Dispose();
	}

	/// <inheritdoc/>
	protected override async Task OnInitializedAsync()
	{
		bool existing = Widget.Id.Length > 0;
		_title = Widget.Title;
		_width = existing ? Widget.Width : _width;
		_height = Widget.Height;
		_kind = Widget.Kind;
		_text = Widget.Options.TryGetValue("text", out JsonElement text) && text.ValueKind == JsonValueKind.String ? text.GetString()! : string.Empty;

		if (Widget.Data is { } data)
		{
			_source = data.Source;
			_scope = data.Scope;
			_dataset = data.Dataset;
			_groupBy.UnionWith(data.GroupBy ?? []);
			_measures.UnionWith(data.Measures ?? []);
		}
		else if (!existing)
		{
			_source = Sources.FirstOrDefault()?.Id ?? TEXT;
		}

		await LoadSourceAsync().ConfigureAwait(true);
		ReadFilters();
	}

	// The editor opens above the widgets, so focus goes to it.
	/// <inheritdoc/>
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		if (firstRender)
		{
			await _section.FocusAsync().ConfigureAwait(true);
		}
	}

	private async Task ChooseSourceAsync(string source)
	{
		_source = source;
		_scope = null;
		_dataset = string.Empty;
		Reset();
		await LoadSourceAsync().ConfigureAwait(true);
	}

	private async Task ChooseScopeAsync(string scope)
	{
		_scope = scope.Length == 0 ? null : scope;
		Reset();
		await LoadCatalogAsync().ConfigureAwait(true);
	}

	private void ChooseDataset(string dataset)
	{
		_dataset = dataset;
		Reset();
		FitKind();
	}

	private void Reset()
	{
		_filters.Clear();
		_groupBy.Clear();
		_measures.Clear();
		_problems = [];
		_preview = null;
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A data source is a plugin; one that fails offers no scope.")]
	private async Task LoadSourceAsync()
	{
		_scopes = [];

		if (Source is { } source)
		{
			try
			{
				_scopes = await source.ListScopesAsync(_lifetime.Token).ConfigureAwait(true);
			}
			catch (Exception) when (!_lifetime.IsCancellationRequested)
			{
			}
		}

		await LoadCatalogAsync().ConfigureAwait(true);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A data source is a plugin; its failure is shown as a problem.")]
	private async Task LoadCatalogAsync()
	{
		_catalog = null;

		if (Source is not { } source)
		{
			return;
		}

		try
		{
			_catalog = await source.GetCatalogAsync(_scope, _lifetime.Token).ConfigureAwait(true);
		}
		catch (Exception) when (!_lifetime.IsCancellationRequested)
		{
			_catalog = new DataCatalog { Status = DataStatus.Failed };
		}

		if (_dataset.Length == 0)
		{
			_dataset = Datasets.Count > 0 ? Datasets[0].Id : string.Empty;
		}

		FitKind();
	}

	private void FitKind()
	{
		IReadOnlyList<string> kinds = KindsOf(Dataset);

		if (!kinds.Contains(_kind) && kinds.Count > 0)
		{
			_kind = kinds[0];
		}
	}

	// Only declared filters with a declared operator are read; anything else in the stored widget is left behind.
	private void ReadFilters()
	{
		foreach (DashboardFilter filter in Widget.Data?.Filters ?? [])
		{
			if (Dataset?.Filters.FirstOrDefault(candidate => candidate.Field == filter.Field) is { } declared
				&& declared.Operators.Where(comparison => FilterChoice.NameOf(comparison) == filter.Operator).ToList() is [var comparison])
			{
				_filters[filter.Field] = new FilterChoice(comparison, filter.Values);
			}
		}
	}

	private DashboardWidget Build()
	{
		Dictionary<string, JsonElement> options = new(Widget.Options, StringComparer.Ordinal);
		options.Remove("text");

		if (_source == TEXT)
		{
			options["text"] = JsonElement.Parse(JsonValue.Create(_text).ToJsonString());

			return Widget with { Kind = DashboardWidgetKinds.TEXT, Title = _title, Width = _width, Height = _height, Data = null, Options = options };
		}

		DashboardWidgetData data = Widget.Data is { } current && current.Source == _source && current.Dataset == _dataset
			? current
			: new DashboardWidgetData { Source = _source, Dataset = _dataset };
		DatasetDescriptor? dataset = Dataset;

		return Widget with
		{
			Kind = _kind,
			Title = _title,
			Width = _width,
			Height = _height,
			Options = options,
			Data = data with
			{
				Scope = _scope,
				Filters = dataset is null ? [] :
				[
					.. dataset.Filters
						.Select(filter => (filter.Field, Choice: _filters.GetValueOrDefault(filter.Field) as FilterChoice))
						.Where(static entry => entry.Choice is { Values.Count: > 0 })
						.Select(static entry => new DashboardFilter { Field = entry.Field, Operator = FilterChoice.NameOf(entry.Choice!.Operator), Values = entry.Choice.Values }),
				],
				GroupBy = Selected(dataset?.GroupBy, _groupBy),
				Measures = Selected(dataset?.Measures, _measures),
			},
		};
	}

	private static List<string>? Selected(IReadOnlyList<string>? offered, HashSet<string> chosen)
		=> offered?.Where(chosen.Contains).ToList() is { Count: > 0 } selected ? selected : null;

	// The limits of a definition and what the dataset declares, as the catalog checks them on a save.
	private bool Check(DashboardWidget widget)
	{
		DashboardDefinition alone = Definition with { Title = "widget", Widgets = [widget with { Id = widget.Id.Length == 0 ? "new" : widget.Id }] };
		List<string> problems = [.. Validator.Validate(alone)];

		if (widget.Data is not null)
		{
			if (_catalog is not { Status: DataStatus.Ok } catalog)
			{
				problems.Add("The data source is not available.");
			}
			else
			{
				problems.AddRange(Validator.ValidateWidget(alone, widget, catalog));
			}
		}

		_problems = [.. problems.Distinct(StringComparer.Ordinal)];

		return _problems.Count == 0;
	}

	private async Task ApplyAsync()
	{
		DashboardWidget widget = Build();

		if (Check(widget))
		{
			await OnApply.InvokeAsync(widget).ConfigureAwait(true);
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A data source is a plugin; its failure is the state of the preview.")]
	private async Task PreviewAsync()
	{
		DashboardWidget widget = Build();
		widget = widget with { Id = widget.Id.Length == 0 ? "preview" : widget.Id };
		_preview = null;
		_answer = null;

		if (!Check(widget))
		{
			return;
		}

		_preview = widget;

		if (widget.Data is null || Source is not { } source)
		{
			return;
		}

		QueryPlan plan = Planner.Plan(Definition with { Widgets = [widget] }, (_, _) => _catalog, _scope, Clock.GetUtcNow());

		try
		{
			DataResult answer = await source.QueryAsync(plan.Queries[0].Query, _lifetime.Token).ConfigureAwait(true);

			// A later preview or change may have replaced this one.
			if (ReferenceEquals(_preview, widget))
			{
				_answer = answer;
			}
		}
		catch (Exception) when (!_lifetime.IsCancellationRequested)
		{
			_answer = DataResult.Failure(DataStatus.Failed, Clock.GetUtcNow());
		}
	}

	private static IReadOnlyList<string> KindsOf(DatasetDescriptor? dataset) => dataset?.Shape switch
	{
		DataShape.Scalar => [DashboardWidgetKinds.STAT],
		DataShape.Series => [DashboardWidgetKinds.TIME_SERIES, DashboardWidgetKinds.TABLE],
		DataShape.Categories => [DashboardWidgetKinds.BAR, DashboardWidgetKinds.STAT, DashboardWidgetKinds.TABLE],
		DataShape.Table => [DashboardWidgetKinds.TABLE],
		_ => [],
	};

	private static string NameOf(string kind) => kind switch
	{
		DashboardWidgetKinds.STAT => "Number",
		DashboardWidgetKinds.TIME_SERIES => "Lines over time",
		DashboardWidgetKinds.BAR => "Bars",
		_ => "Table",
	};

	private RenderFragment Selection(string legend, string testId, IReadOnlyList<string> offered, HashSet<string> chosen) => builder =>
	{
		if (offered.Count == 0)
		{
			return;
		}

		builder.OpenElement(0, "fieldset");
		builder.AddAttribute(1, "class", "dash-filter");
		builder.OpenElement(2, "legend");
		builder.AddContent(3, legend);
		builder.CloseElement();

		foreach (string name in offered)
		{
			builder.OpenElement(4, "label");
			builder.AddAttribute(5, "class", "dash-check");
			builder.OpenElement(6, "input");
			builder.AddAttribute(7, "type", "checkbox");
			builder.AddAttribute(8, "data-testid", $"{testId}-{name}");
			builder.AddAttribute(9, "checked", chosen.Contains(name));
			builder.AddAttribute(10, "onchange", EventCallback.Factory.Create<ChangeEventArgs>(this, args => _ = args.Value is true ? chosen.Add(name) : chosen.Remove(name)));
			builder.CloseElement();
			builder.OpenElement(11, "span");
			builder.AddContent(12, name);
			builder.CloseElement();
			builder.CloseElement();
		}

		builder.CloseElement();
	};
}
