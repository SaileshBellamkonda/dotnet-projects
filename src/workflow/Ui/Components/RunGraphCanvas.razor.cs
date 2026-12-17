// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.History;

using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>The run graph on a flow canvas that can be panned, zoomed and searched.</summary>
[SuppressMessage("Usage", "CA1816:Dispose methods should call SuppressFinalize", Justification = "A component holds managed resources only and has no finalizer; the renderer disposes it.")]
public partial class RunGraphCanvas
{
	private const string SCRIPT_PATH = "./_content/GoldBull.Workflow.Ui/Components/RunGraphCanvas.razor.js";

	private const double MIN_ZOOM = 0.2;
	private const double MAX_ZOOM = 2;

	// A graph that fits below this scale shows its start instead, so that it stays readable.
	private const double FIT_MIN_ZOOM = 0.5;

	private const double PAN_STEP = 48;

	// Only a large graph draws the nodes in view alone: the others are then out of reach of the Tab key until moved to.
	private const int RENDER_ALL_UP_TO = 200;

	private readonly string _idPrefix = $"wf-graph-{Guid.NewGuid():N}";
	private readonly Dictionary<long, string> _predecessors = [];
	private ElementReference _root;
	private FlowCanvas? _canvas;
	private RunGraph? _drawnGraph;
	private IReadOnlyList<FlowNode> _nodes = [];
	private IReadOnlyList<FlowEdge> _edges = [];
	private IJSObjectReference? _module;
	private IJSObjectReference? _controller;
	private DotNetObjectReference<ViewBridge>? _bridge;
	private string? _query;
	private string? _searchResult;
	private bool _ready;
	private bool _disposed;

	/// <summary>Gets or sets the graph to draw.</summary>
	[Parameter]
	[EditorRequired]
	public required RunGraph Graph { get; set; }

	/// <summary>
	/// Gets or sets what hovering or focusing a node shows of its input and output, keyed by
	/// <see cref="RunGraphNode.Id"/>.
	/// </summary>
	[Parameter]
	public IReadOnlyDictionary<long, RunGraphNodePreview>? Previews { get; set; }

	/// <summary>Gets or sets the <see cref="RunGraphNode.Id"/> of the selected node.</summary>
	[Parameter]
	public long? SelectedNodeId { get; set; }

	/// <summary>Gets or sets what is told the id of a node the user selected, directly or through the search.</summary>
	[Parameter]
	public EventCallback<long?> SelectedNodeIdChanged { get; set; }

	/// <summary>Gets or sets the accessible name of the graph.</summary>
	[Parameter]
	public string AriaLabel { get; set; } = "Run graph";

	/// <summary>Gets or sets additional CSS classes of the outer element.</summary>
	[Parameter]
	public string? Class { get; set; }

	/// <inheritdoc/>
	protected override void OnParametersSet()
	{
		ArgumentNullException.ThrowIfNull(Graph);

		if (ReferenceEquals(_drawnGraph, Graph))
		{
			return;
		}

		_drawnGraph = Graph;
		(_nodes, _edges) = RunGraphFlow.Create(Graph);
		_searchResult = null;

		_predecessors.Clear();
		Dictionary<long, RunGraphNode> byId = Graph.Nodes.ToDictionary(static node => node.Id);
		foreach (IGrouping<long, RunGraphEdge> incoming in Graph.Edges
			.Where(edge => byId.ContainsKey(edge.SourceId) && byId.ContainsKey(edge.TargetId))
			.GroupBy(static edge => edge.TargetId))
		{
			_predecessors[incoming.Key] = $"Scheduled after {string.Join(", ", incoming.Select(edge => RunGraphText.Title(byId[edge.SourceId])))}.";
		}
	}

	/// <inheritdoc/>
	protected override async Task OnAfterRenderAsync(bool firstRender)
	{
		if (!firstRender)
		{
			return;
		}

		try
		{
			IJSObjectReference? module = await Runtime.InvokeAsync<IJSObjectReference?>("import", SCRIPT_PATH).ConfigureAwait(true);

			// Gone while the script was on its way: nothing else would release it.
			if (_disposed)
			{
				if (module is not null)
				{
					await module.DisposeAsync().ConfigureAwait(true);
				}

				return;
			}

			_module = module;

			if (_module is not null)
			{
				_bridge = DotNetObjectReference.Create(new ViewBridge(this));
				IJSObjectReference? controller = await _module.InvokeAsync<IJSObjectReference?>("attach", _root, _bridge).ConfigureAwait(true);

				// Disposal found no controller to stop, so what has just arrived is stopped here.
				if (_disposed)
				{
					await DetachAsync(controller).ConfigureAwait(true);
					return;
				}

				_controller = controller;
			}
		}
		catch (JSException)
		{
			// Without the script the pointer still moves the view; the keys and the descriptions of the nodes are missing.
		}
		catch (JSDisconnectedException)
		{
			// The circuit is gone, and the page with it.
		}
	}

	/// <summary>Detaches the script from the graph.</summary>
	/// <returns>A task that completes once the browser has been told to stop listening.</returns>
	public async ValueTask DisposeAsync()
	{
		if (_disposed)
		{
			return;
		}

		_disposed = true;

		try
		{
			await DetachAsync(_controller).ConfigureAwait(true);

			if (_module is not null)
			{
				await _module.DisposeAsync().ConfigureAwait(true);
			}
		}
		catch (JSException)
		{
			// Nothing left to detach.
		}
		catch (JSDisconnectedException)
		{
			// The circuit is gone, and the listeners with it.
		}
		finally
		{
			_bridge?.Dispose();
		}
	}

	private static async Task DetachAsync(IJSObjectReference? controller)
	{
		if (controller is not null)
		{
			await controller.InvokeVoidAsync("dispose").ConfigureAwait(true);
			await controller.DisposeAsync().ConfigureAwait(true);
		}
	}

	private static string Key(long id) => id.ToString(CultureInfo.InvariantCulture);

	private static string KindClass(RunGraphNodeKind kind) => kind switch
	{
		RunGraphNodeKind.Start => "wf-graph-node--start",
		RunGraphNodeKind.End => "wf-graph-node--end",
		RunGraphNodeKind.ContinuedAsNew => "wf-graph-node--continued",
		RunGraphNodeKind.Step => "wf-graph-node--step",
		RunGraphNodeKind.SubWorkflow => "wf-graph-node--sub-workflow",
		RunGraphNodeKind.EntityCall => "wf-graph-node--entity-call",
		RunGraphNodeKind.EventWait => "wf-graph-node--event",
		RunGraphNodeKind.Timer => "wf-graph-node--timer",
		RunGraphNodeKind.Approval => "wf-graph-node--approval",
		_ => "wf-graph-node--lock",
	};

	private static string StateClass(RunGraphNodeState state) => state switch
	{
		RunGraphNodeState.Pending => "wf-state--pending",
		RunGraphNodeState.Scheduled => "wf-state--scheduled",
		RunGraphNodeState.Waiting => "wf-state--waiting",
		RunGraphNodeState.Held => "wf-state--held",
		RunGraphNodeState.Completed => "wf-state--completed",
		RunGraphNodeState.Failed => "wf-state--failed",
		RunGraphNodeState.TimedOut => "wf-state--timed-out",
		RunGraphNodeState.Terminated => "wf-state--terminated",
		RunGraphNodeState.Canceled => "wf-state--canceled",
		RunGraphNodeState.ContinuedAsNew => "wf-state--continued",
		RunGraphNodeState.Approved => "wf-state--approved",
		RunGraphNodeState.Denied => "wf-state--denied",
		RunGraphNodeState.Queued => "wf-state--queued",
		RunGraphNodeState.Running => "wf-state--running",
		_ => "wf-state--not-recorded",
	};

	// The classes of the component kit's style sheet that carry the colour of a tone.
	private static string ToneClass(UiTone tone) => tone switch
	{
		UiTone.Primary => "ui-tone-primary",
		UiTone.Info => "ui-tone-info",
		UiTone.Success => "ui-tone-success",
		UiTone.Warning => "ui-tone-warning",
		UiTone.Error => "ui-tone-error",
		_ => "ui-tone-default",
	};

	private static string Shorten(string text)
	{
		const int LENGTH = RunGraphPreviews.PREVIEW_LENGTH;

		if (text.Length <= LENGTH)
		{
			return text;
		}

		// Never half of a surrogate pair.
		return string.Concat(text.AsSpan(0, char.IsHighSurrogate(text[LENGTH - 1]) ? LENGTH - 1 : LENGTH), "…");
	}

	private bool IsSelected(RunGraphNode node) => SelectedNodeId == node.Id;

	private string NodeClass(RunGraphNode node)
		=> $"wf-graph-node {KindClass(node.Kind)} {StateClass(node.State)}{(IsSelected(node) ? " wf-graph-node--selected" : null)}";

	// The host of a node cannot say that it is pressed, so the name says that it is selected.
	private string AccessibleName(FlowNode item)
	{
		RunGraphNode node = (RunGraphNode)item.Data!;
		string name = RunGraphText.AccessibleName(node);

		return IsSelected(node) ? $"{name}, selected" : name;
	}

	private string MapColor(FlowNode item)
	{
		RunGraphNode node = (RunGraphNode)item.Data!;

		if (IsSelected(node))
		{
			return "var(--color-ring)";
		}

		return RunGraphText.StateColor(node.State) switch
		{
			UiTone.Success => "var(--color-success)",
			UiTone.Error => "var(--color-destructive)",
			UiTone.Warning => "var(--color-warning)",
			UiTone.Info => "var(--color-info)",
			UiTone.Primary => "var(--color-primary)",
			_ => "var(--color-muted-foreground)",
		};
	}

	private string Describers(RunGraphNode node)
		=> _predecessors.ContainsKey(node.Id)
			? $"{_idPrefix}-after-{Key(node.Id)} {_idPrefix}-preview-{Key(node.Id)}"
			: $"{_idPrefix}-preview-{Key(node.Id)}";

	private Task SelectAsync(FlowNode item) => SelectedNodeIdChanged.InvokeAsync(((RunGraphNode)item.Data!).Id);

	private Task ZoomInAsync() => _canvas?.ZoomInAsync() ?? Task.CompletedTask;

	private Task ZoomOutAsync() => _canvas?.ZoomOutAsync() ?? Task.CompletedTask;

	private Task FitAsync()
		=> _canvas?.FitViewAsync(new FlowFitViewOptions(
			MinZoom: FIT_MIN_ZOOM,
			MaxZoom: 1,
			AnchorNodeId: RunGraphFlow.Id(RunGraph.START_NODE_ID),
			AnchorAlign: FlowAnchorAlign.Start)) ?? Task.CompletedTask;

	// The canvas fits by itself once, up to its largest zoom; the first time, it is fitted again within the readable
	// range, and a graph that opens with a selected node shows it.
	private async Task OnFittedAsync()
	{
		if (_ready || _disposed)
		{
			return;
		}

		_ready = true;
		await FitAsync().ConfigureAwait(true);

		if (SelectedNodeId is { } selected)
		{
			await CenterAsync(selected).ConfigureAwait(true);
		}
	}

	private Task CenterAsync(long nodeId)
	{
		string id = RunGraphFlow.Id(nodeId);

		return _canvas is not null && _nodes.FirstOrDefault(node => string.Equals(node.Id, id, StringComparison.Ordinal)) is { } found
			? _canvas.SetCenterAsync(found.X + (RunGraphLayout.NODE_WIDTH / 2d), found.Y + (RunGraphLayout.NODE_HEIGHT / 2d))
			: Task.CompletedTask;
	}

	private Task ZoomAboutAsync(double factor, double x, double y)
	{
		if (_canvas is not { CurrentViewport: { } view } canvas || !(factor > 0))
		{
			return Task.CompletedTask;
		}

		// The point of the graph under (x, y) is put back there at the new zoom.
		double zoom = Math.Clamp(view.Zoom * factor, MIN_ZOOM, MAX_ZOOM);
		double scale = zoom / view.Zoom;

		return canvas.SetViewportAsync(new FlowViewport(x - ((x - view.X) * scale), y - ((y - view.Y) * scale), zoom));
	}

	private Task MoveAsync(double x, double y)
		=> _canvas is { CurrentViewport: { } view } canvas
			? canvas.SetViewportAsync(new FlowViewport(view.X + x, view.Y + y, view.Zoom))
			: Task.CompletedTask;

	private Task OnKeyAsync(string key) => key switch
	{
		"ArrowLeft" => MoveAsync(PAN_STEP, 0),
		"ArrowRight" => MoveAsync(-PAN_STEP, 0),
		"ArrowUp" => MoveAsync(0, PAN_STEP),
		"ArrowDown" => MoveAsync(0, -PAN_STEP),
		"+" or "=" => ZoomInAsync(),
		"-" => ZoomOutAsync(),
		"0" => FitAsync(),
		_ => Task.CompletedTask,
	};

	private void OnQueryChanged(string? query)
	{
		_query = query;
		_searchResult = null;
	}

	// Each further search for the same text moves on to the next node that matches.
	private async Task SearchAsync()
	{
		string text = _query?.Trim() ?? string.Empty;
		if (text.Length == 0)
		{
			_searchResult = null;
			return;
		}

		List<RunGraphNode> matches = [.. Graph.Nodes.Where(node => RunGraphText.Title(node).Contains(text, StringComparison.OrdinalIgnoreCase))];
		if (matches.Count == 0)
		{
			_searchResult = $"No step matches \"{text}\".";
			return;
		}

		int next = (matches.FindIndex(node => node.Id == SelectedNodeId) + 1) % matches.Count;
		RunGraphNode match = matches[next];
		_searchResult = string.Create(CultureInfo.InvariantCulture, $"Match {next + 1} of {matches.Count}: {RunGraphText.Title(match)}.");

		await SelectedNodeIdChanged.InvokeAsync(match.Id).ConfigureAwait(true);
		await CenterAsync(match.Id).ConfigureAwait(true);
	}

	/// <summary>What the script beside the component calls. Its methods are public because only those can be called.</summary>
	/// <param name="canvas">The component.</param>
	internal sealed class ViewBridge(RunGraphCanvas canvas)
	{
		/// <summary>Moves or zooms the view as a key asks.</summary>
		/// <param name="key">The key as the browser names it.</param>
		/// <returns>A task that completes once the view has been told.</returns>
		[JSInvokable]
		public Task PressAsync(string key) => canvas.InvokeAsync(() => canvas.OnKeyAsync(key));

		/// <summary>Zooms the view about a point of the canvas, which stays where it is.</summary>
		/// <param name="factor">What to multiply the zoom by; the zoom stays within its limits.</param>
		/// <param name="x">The distance of the point from the left edge of the canvas, in pixels.</param>
		/// <param name="y">The distance of the point from the top edge of the canvas, in pixels.</param>
		/// <returns>A task that completes once the view has been told.</returns>
		[JSInvokable]
		public Task ZoomAsync(double factor, double x, double y) => canvas.InvokeAsync(() => canvas.ZoomAboutAsync(factor, x, y));

		/// <summary>Brings a node into view.</summary>
		/// <param name="nodeId">The id of the node, as the canvas names it.</param>
		/// <returns>A task that completes once the view has been told.</returns>
		[JSInvokable]
		public Task RevealAsync(string nodeId)
			=> long.TryParse(nodeId, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long id)
				? canvas.InvokeAsync(() => canvas.CenterAsync(id))
				: Task.CompletedTask;
	}
}
