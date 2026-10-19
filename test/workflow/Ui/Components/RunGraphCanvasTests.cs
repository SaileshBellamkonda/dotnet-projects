// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Covers <see cref="RunGraphCanvas"/>: its nodes, edges, previews, search, tools and minimap, and where a zoom about a
/// point leaves the view. The gestures, the keys of the view and dismissing a preview happen in the browser and are not
/// covered here.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunGraphCanvasTests : WorkflowUiTestContext
{
	[Fact]
	public void EveryNode_IsOneTabStopNamedByWhatItIsAndItsState()
	{
		IRenderedComponent<RunGraphCanvas> cut = RenderGraph(RunGraphFixtures.Sequential);

		IReadOnlyList<IElement> nodes = cut.FindAll("[data-flow-node]");

		Assert.Equal(
			["Start, completed", "Step Reserve, completed", "Step Charge, completed", "End, completed"],
			nodes.Select(node => node.GetAttribute("aria-label")));

		// The host of the canvas is the tab stop; a control inside it would be a second one.
		Assert.All(nodes, node =>
		{
			Assert.Equal("0", node.GetAttribute("tabindex"));
			Assert.Empty(node.QuerySelectorAll("button, a, input, [tabindex]"));
		});
		Assert.Equal(["-1", "2", "5", "-2"], cut.FindAll("[data-testid=wf-graph-node]").Select(node => node.GetAttribute("data-node-id")));
	}

	[Theory]
	[InlineData(1.2, 1.2)]
	[InlineData(0.5, 0.5)]
	[InlineData(100, 2)]
	public async Task ZoomingAboutAPoint_KeepsThatPointStill(double factor, double expectedZoom)
	{
		BunitJSModuleInterop module = JSInterop.SetupModule("./_content/GoldBull.Workflow.Ui/Components/RunGraphCanvas.razor.js");
		IRenderedComponent<RunGraphCanvas> cut = RenderGraph(RunGraphFixtures.Sequential);
		RunGraphCanvas.ViewBridge bridge = ((DotNetObjectReference<RunGraphCanvas.ViewBridge>)module.Invocations["attach"][0].Arguments[1]!).Value;
		FlowCanvas canvas = cut.FindComponent<FlowCanvas>().Instance;
		await cut.InvokeAsync(() => canvas.SetViewportAsync(new FlowViewport(30, 40, 1))).ConfigureAwait(true);

		await bridge.ZoomAsync(factor, 230, 140).ConfigureAwait(true);

		FlowViewport view = canvas.CurrentViewport!;
		Assert.Equal(expectedZoom, view.Zoom, 6);
		Assert.Equal(200, (230 - view.X) / view.Zoom, 4);
		Assert.Equal(100, (140 - view.Y) / view.Zoom, 4);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the handle is what the component under test has to do.")]
	public async Task AControllerThatArrivesAfterTheGraphIsGone_IsReleased()
	{
		ImportHandler import = new("./_content/GoldBull.Workflow.Ui/Components/RunGraphCanvas.razor.js");
		JSInterop.AddInvocationHandler(import);
		LateModule module = new();
		import.SetResult(module);
		RenderGraph(RunGraphFixtures.Sequential);
		await module.Asked.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		await DisposeComponentsAsync().ConfigureAwait(true);

		module.Answer();

		await module.Handle.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Equal(["dispose"], module.Handle.Calls);
	}

	[Fact]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Releasing the module is what the component under test has to do.")]
	public async Task AScriptThatArrivesAfterTheGraphIsGone_IsReleased()
	{
		const string script = "./_content/GoldBull.Workflow.Ui/Components/RunGraphCanvas.razor.js";
		ImportHandler import = new(script);
		JSInterop.AddInvocationHandler(import);
		RenderGraph(RunGraphFixtures.Sequential);
		await DisposeComponentsAsync().ConfigureAwait(true);
		Handle module = new();

		import.SetResult(module);

		await module.Released.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.Empty(module.Calls);
	}

	[Fact]
	public void AnUnrecordedOutcome_ReadsAsNotRecorded()
	{
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.ContinueAsNew, "ContinuedAsNew")));

		Assert.Contains(cut.FindAll("[data-flow-node]"), node => node.GetAttribute("aria-label") == "Step Poll, not recorded");
		Assert.Single(cut.FindAll(".wf-graph-node--continued"));
		Assert.Empty(cut.FindAll(".wf-graph-node--end"));
	}

	[Fact]
	public void EachNode_SaysWhatItWasScheduledAfter()
	{
		IRenderedComponent<RunGraphCanvas> cut = RenderGraph(RunGraphFixtures.Sequential);

		Assert.Equal(3, cut.FindAll("path[data-flow-edge]").Count);
		Assert.Contains("scheduled after", cut.Find("[data-testid=wf-graph-legend]").TextContent, StringComparison.Ordinal);

		// A drawing is not read out, so each node also says what it follows; the script puts these ids on its host.
		string describers = cut.Find("[data-node-id='5']").GetAttribute("data-describedby")!;
		string relation = describers.Split(' ')[0];
		Assert.Equal("Scheduled after Reserve.", cut.Find($"#{relation}").TextContent);
	}

	[Fact]
	public void ChoosingANode_ReportsItsIdAndTheNameSaysItIsSelected()
	{
		long? selected = null;
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.Sequential))
			.Add(canvas => canvas.SelectedNodeIdChanged, (long? id) => selected = id));

		cut.Find("[aria-label='Step Reserve, completed']").Click();
		cut.Render(parameters => parameters.Add(canvas => canvas.SelectedNodeId, selected));

		Assert.Equal(2, selected);
		Assert.Equal(
			["Start, completed", "Step Reserve, completed, selected", "Step Charge, completed", "End, completed"],
			cut.FindAll("[data-flow-node]").Select(node => node.GetAttribute("aria-label")));
		Assert.Single(cut.FindAll(".wf-graph-node--selected[data-node-id='2']"));
	}

	[Theory]
	[InlineData("Enter")]
	[InlineData(" ")]
	public void EnterAndSpaceOnANode_SelectIt(string key)
	{
		long? selected = null;
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.Sequential))
			.Add(canvas => canvas.SelectedNodeIdChanged, (long? id) => selected = id));

		cut.Find("[aria-label='Step Charge, completed']").KeyDown(new KeyboardEventArgs { Key = key });

		Assert.Equal(5, selected);
	}

	[Fact]
	public void TheCanvas_IsReadOnlyWithAViewThatSaysItsKeys()
	{
		IRenderedComponent<RunGraphCanvas> cut = RenderGraph(RunGraphFixtures.Sequential);

		FlowCanvas canvas = cut.FindComponent<FlowCanvas>().Instance;
		Assert.True(canvas.Readonly);
		Assert.False(canvas.ZoomOnScroll);
		Assert.False(canvas.OnlyRenderVisibleNodes);
		Assert.Equal("Run graph. Arrow keys move the view, plus and minus zoom, zero fits.", cut.Find("[data-testid=wf-graph-viewport]").GetAttribute("aria-label"));
		Assert.Single(cut.FindAll("[data-testid=wf-graph-zoom-in]"));
		Assert.Single(cut.FindAll("[data-testid=wf-graph-zoom-out]"));
		Assert.Single(cut.FindAll("[data-testid=wf-graph-fit]"));
	}

	[Fact]
	public async Task TheGraph_IsMarkedReadyOnceTheCanvasHasFittedIt()
	{
		IRenderedComponent<RunGraphCanvas> cut = RenderGraph(RunGraphFixtures.Sequential);
		Assert.Null(cut.Find("[data-testid=wf-graph]").GetAttribute("data-ready"));

		await cut.InvokeAsync(() => cut.FindComponent<FlowCanvas>().Instance.FitCompleted(0, 0, 1)).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Equal("true", cut.Find("[data-testid=wf-graph]").GetAttribute("data-ready")));
	}

	[Fact]
	public void APreview_ShowsTheStartOfEachPayloadAndItsSize()
	{
		Dictionary<long, RunGraphNodePreview> previews = new()
		{
			[2] = new RunGraphNodePreview
			{
				Input = new RunGraphPayloadSummary { Preview = "{\"sku\":", Size = 2048 },
				Output = new RunGraphPayloadSummary { Preview = "true", Size = 4 },
			},
		};

		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.Sequential))
			.Add(canvas => canvas.Previews, previews));

		IElement node = cut.Find(".wf-graph-node[data-node-id='2']");
		IElement preview = node.QuerySelector(".wf-graph-preview")!;
		Assert.Equal("tooltip", preview.GetAttribute("role"));
		Assert.Contains(preview.Id!, node.GetAttribute("data-describedby"), StringComparison.Ordinal);
		Assert.Equal(["Input (2 KB)", "Output (4 B)"], preview.QuerySelectorAll(".wf-graph-preview-label").Select(label => label.TextContent));
		Assert.Equal(["{\"sku\":…", "true"], preview.QuerySelectorAll(".wf-graph-preview-payload").Select(payload => payload.TextContent));
	}

	[Fact]
	public void Search_SelectsEachMatchInTurn()
	{
		long? selected = null;
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.DurableRetry))
			.Add(canvas => canvas.SelectedNodeIdChanged, (long? id) => selected = id));

		Search(cut, "charge");

		Assert.Equal(2, selected);
		Assert.Equal("Match 1 of 2: Charge.", cut.Find("[data-testid=wf-graph-search-result]").TextContent);

		cut.Render(parameters => parameters.Add(canvas => canvas.SelectedNodeId, selected));
		cut.Find("form").Submit();

		Assert.Equal(8, selected);
		Assert.Equal("Match 2 of 2: Charge.", cut.Find("[data-testid=wf-graph-search-result]").TextContent);
	}

	[Fact]
	public void Search_WithoutAMatch_SaysSoAndSelectsNothing()
	{
		long? selected = null;
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.Sequential))
			.Add(canvas => canvas.SelectedNodeIdChanged, (long? id) => selected = id));

		Search(cut, "missing");

		Assert.Null(selected);
		Assert.Equal("No step matches \"missing\".", cut.Find("[data-testid=wf-graph-search-result]").TextContent);
	}

	[Theory]
	[InlineData("char")]
	[InlineData("")]
	public void Search_ForgetsItsResultAsSoonAsTheTextChanges(string changedTo)
	{
		IRenderedComponent<RunGraphCanvas> cut = Render<RunGraphCanvas>(parameters => parameters
			.Add(canvas => canvas.Graph, RunGraphBuilder.Build(RunGraphFixtures.DurableRetry)));
		Search(cut, "charge");
		Assert.NotEmpty(cut.Find("[data-testid=wf-graph-search-result]").TextContent);

		cut.Find("input[type=search]").Input(changedTo);

		Assert.Empty(cut.Find("[data-testid=wf-graph-search-result]").TextContent);
	}

	[Fact]
	public void TheMinimap_HasEveryNode()
	{
		IRenderedComponent<RunGraphCanvas> cut = RenderGraph(RunGraphFixtures.Sequential);

		// One mark per node, then the frame of the view.
		Assert.Equal(4, cut.FindAll("[data-testid=wf-graph-minimap] rect[fill='var(--color-success)']").Count);
	}

	private static void Search(IRenderedComponent<RunGraphCanvas> cut, string text)
	{
		cut.Find("input[type=search]").Input(text);
		cut.Find("form").Submit();
	}

	private IRenderedComponent<RunGraphCanvas> RenderGraph(IReadOnlyList<WorkflowHistoryEventResponse> history)
		=> Render<RunGraphCanvas>(parameters => parameters.Add(canvas => canvas.Graph, RunGraphBuilder.Build(history)));

	// bUnit sets up a module only with its import already done, so the import gets a handler that waits for the test.
	private sealed class ImportHandler(string path) : JSRuntimeInvocationHandler<IJSObjectReference>(
		invocation => invocation.Identifier == "import" && Equals(invocation.Arguments[0], path),
		isCatchAllHandler: false);

	// A module whose "attach" answers when the test says so, with a handle that records what is done with it.
	private sealed class LateModule : IJSObjectReference
	{
		private readonly TaskCompletionSource<IJSObjectReference> _answer = new(TaskCreationOptions.RunContinuationsAsynchronously);
		private readonly TaskCompletionSource _asked = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public Task Asked => _asked.Task;

		public Handle Handle { get; } = new();

		public void Answer() => _answer.SetResult(Handle);

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			if (identifier != "attach")
			{
				return ValueTask.FromResult<TValue>(default!);
			}

			_asked.TrySetResult();

			return new ValueTask<TValue>(AnswerAsync<TValue>());
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;

		private async Task<TValue> AnswerAsync<TValue>() => (TValue)await _answer.Task.ConfigureAwait(false);
	}

	private sealed class Handle : IJSObjectReference
	{
		private readonly TaskCompletionSource _released = new(TaskCreationOptions.RunContinuationsAsynchronously);

		public List<string> Calls { get; } = [];

		public Task Released => _released.Task;

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, object?[]? args)
		{
			Calls.Add(identifier);

			return ValueTask.FromResult<TValue>(default!);
		}

		public ValueTask<TValue> InvokeAsync<TValue>(string identifier, CancellationToken cancellationToken, object?[]? args)
			=> InvokeAsync<TValue>(identifier, args);

		public ValueTask DisposeAsync()
		{
			_released.TrySetResult();

			return ValueTask.CompletedTask;
		}
	}
}
