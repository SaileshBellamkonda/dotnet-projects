// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Xml.Linq;

using AngleSharp.Dom;

using Microsoft.JSInterop;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Covers <see cref="RunExport"/>: the SVG of a run, the history read in full across its pages, and an export that
/// fails. The download itself is the script's, so the tests read what the component hands to it.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RunExportTests : WorkflowUiTestContext
{
	private const string GRAPH_BUTTON = "Export graph (SVG)";
	private const string HISTORY_BUTTON = "Export history (JSON)";

	private static readonly XNamespace _svg = "http://www.w3.org/2000/svg";

	private static readonly RunGraph _graph = new()
	{
		Nodes =
		[
			new RunGraphNode { Id = RunGraph.START_NODE_ID, Kind = RunGraphNodeKind.Start, State = RunGraphNodeState.Completed, Input = "\"start-payload\"" },
			new RunGraphNode { Id = 2, Kind = RunGraphNodeKind.Step, State = RunGraphNodeState.Completed, Name = "Reserve <stock> & \"more\"\u0001 \U0001F4E6", Input = "\"step-payload\"" },
			new RunGraphNode { Id = 3, Kind = RunGraphNodeKind.Step, State = RunGraphNodeState.Failed, Name = "ChargeTheCustomerForEverythingInTheOrderIncludingShipping" },
			new RunGraphNode { Id = RunGraph.END_NODE_ID, Kind = RunGraphNodeKind.End, State = RunGraphNodeState.Failed },
		],
		Edges =
		[
			new RunGraphEdge { SourceId = RunGraph.START_NODE_ID, TargetId = 2 },
			new RunGraphEdge { SourceId = 2, TargetId = 3 },
			new RunGraphEdge { SourceId = 3, TargetId = RunGraph.END_NODE_ID },
		],
	};

	private readonly BunitJSModuleInterop _script;

	/// <summary>Stands in for the script that downloads a file.</summary>
	public RunExportTests()
	{
		_script = JSInterop.SetupModule("./_content/GoldBull.Workflow.Ui/Components/RunExport.razor.js");
		_script.Mode = JSRuntimeMode.Loose;
	}

	[Fact]
	public void TheGraph_IsSavedAsAStandaloneSvgWithTheLabelOfEveryNode()
	{
		IRenderedComponent<RunExport> cut = RenderExport();

		Button(cut, GRAPH_BUTTON).Click();

		cut.WaitForAssertion(() => Assert.Single(_script.Invocations["download"]));
		(string fileName, string contentType, string content) = Downloaded();
		Assert.Equal("workflow-orders_1-e-1-graph.svg", fileName);
		Assert.Equal("image/svg+xml", contentType);

		XDocument document = XDocument.Parse(content);
		Assert.Equal(_svg + "svg", document.Root!.Name);
		Assert.Equal("Order run of orders/1", document.Root.Element(_svg + "title")!.Value);
		List<string> texts = [.. document.Descendants(_svg + "text").Select(static text => text.Value)];
		Assert.Contains("Start", texts);
		Assert.Contains("Reserve <stock> & \"more\"� \U0001F4E6", texts);
		Assert.Contains("ChargeTheCustomerForEverythingInTheOrderIncludingShipping", texts);
		Assert.Contains("End", texts);
		Assert.Contains("Step · Failed", texts);
		Assert.Equal(3, document.Root.Elements(_svg + "path").Count());
		Assert.DoesNotContain("var(", content, StringComparison.Ordinal);
		Assert.DoesNotContain("payload", content, StringComparison.Ordinal);
	}

	[Fact]
	public void TheHistory_HoldsEveryEventInFullAcrossItsPages()
	{
		ApiClient.HistoryPage = static (afterSequence, _) => afterSequence is null
			? Page([Event(0, "first"), Event(1, "second")], next: "1")
			: Page([Event(2, "third")], next: null);
		IRenderedComponent<RunExport> cut = RenderExport();

		Button(cut, HISTORY_BUTTON).Click();

		cut.WaitForAssertion(() => Assert.Single(_script.Invocations["download"]));
		(string fileName, string contentType, string content) = Downloaded();
		Assert.Equal("workflow-orders_1-e-1-history.json", fileName);
		Assert.Equal("application/json", contentType);
		Assert.Equal([((long?)null, (int?)500, (bool?)false), (1L, 500, false)], ApiClient.HistoryPageReads);

		using JsonDocument document = JsonDocument.Parse(content);
		Assert.Equal("default", document.RootElement.GetProperty("taskHub").GetString());
		Assert.Equal("orders/1", document.RootElement.GetProperty("instanceId").GetString());
		Assert.Equal("e-1", document.RootElement.GetProperty("executionId").GetString());
		List<JsonElement> events = [.. document.RootElement.GetProperty("events").EnumerateArray()];
		Assert.Equal([0L, 1L, 2L], events.Select(static entry => entry.GetProperty("sequenceNumber").GetInt64()));
		Assert.Equal(["first", "second", "third"], events.Select(static entry => entry.GetProperty("raw").GetProperty("input").GetString()!));
		Assert.All(events, static entry => Assert.Equal("StepScheduled", entry.GetProperty("eventType").GetString()));
	}

	[Fact]
	public void APageThatFails_SavesNothingAndSaysWhy()
	{
		ApiClient.HistoryPage = static (afterSequence, _) => afterSequence is null
			? Page([Event(0, "first")], next: "0")
			: FakeWorkflowApiClient.NotFound<IReadOnlyList<WorkflowHistoryEventResponse>>();
		IRenderedComponent<RunExport> cut = RenderExport();

		Button(cut, HISTORY_BUTTON).Click();

		cut.WaitForAssertion(() => Assert.Contains("Could not export the history (404).", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(_script.Invocations["download"]);
		Assert.False(Button(cut, HISTORY_BUTTON).HasAttribute("disabled"));
	}

	[Fact]
	public void AnApiThatDoesNotMoveOnToTheNextPage_IsNotReadForEver()
	{
		ApiClient.HistoryPage = static (_, _) => Page([Event(0, "first")], next: "0");
		IRenderedComponent<RunExport> cut = RenderExport();

		Button(cut, HISTORY_BUTTON).Click();

		cut.WaitForAssertion(() => Assert.Contains("did not move on to the next page", cut.Markup, StringComparison.Ordinal));
		Assert.Equal(2, ApiClient.HistoryPageReads.Count);
		Assert.Empty(_script.Invocations["download"]);
	}

	[Fact]
	public void WithoutAGraphOrAnExecution_NothingCanBeExported()
	{
		IRenderedComponent<RunExport> cut = Render<RunExport>(parameters => parameters.Add(export => export.InstanceId, "orders/1"));

		Assert.True(Button(cut, GRAPH_BUTTON).HasAttribute("disabled"));
		Assert.True(Button(cut, HISTORY_BUTTON).HasAttribute("disabled"));
	}

	private static WorkflowHistoryEventResponse Event(long sequenceNumber, string input)
	{
		using JsonDocument raw = JsonDocument.Parse($$"""{"input":"{{input}}"}""");

		return new WorkflowHistoryEventResponse
		{
			SequenceNumber = sequenceNumber,
			EventType = "StepScheduled",
			Raw = raw.RootElement.Clone(),
		};
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<IReadOnlyList<WorkflowHistoryEventResponse>> Page(IReadOnlyList<WorkflowHistoryEventResponse> events, string? next)
	{
		HttpResponseMessage message = new(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() };

		if (next is not null)
		{
			message.Headers.Add("X-Next-Sequence", next);
		}

		return new(message, events, new RefitSettings());
	}

	private static IElement Button(IRenderedComponent<RunExport> cut, string text)
		=> cut.FindAll("button").Single(button => string.Equals(button.TextContent.Trim(), text, StringComparison.Ordinal));

	private IRenderedComponent<RunExport> RenderExport() => Render<RunExport>(parameters => parameters
		.Add(export => export.Graph, _graph)
		.Add(export => export.InstanceId, "orders/1")
		.Add(export => export.ExecutionId, "e-1")
		.Add(export => export.WorkflowName, "Order"));

	// The one file handed to the script. A closed memory stream still gives up what it held.
	private (string FileName, string ContentType, string Content) Downloaded()
	{
		JSRuntimeInvocation invocation = Assert.Single(_script.Invocations["download"]);
		MemoryStream stream = (MemoryStream)((DotNetStreamReference)invocation.Arguments[2]!).Stream;

		return ((string)invocation.Arguments[0]!, (string)invocation.Arguments[1]!, Encoding.UTF8.GetString(stream.ToArray()));
	}
}
