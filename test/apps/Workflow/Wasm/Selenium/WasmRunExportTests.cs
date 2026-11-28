// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// What the export actions of the run screen hand to the browser: the history of the execution as JSON and its graph as
/// an SVG document, saved as files.
/// The screens run in the browser here, in the WebAssembly render mode.
/// </summary>
/// <remarks>
/// <para>
/// A file is saved by the browser alone, from a link to data that the page made, so only a real browser shows that the
/// action ends in a file with the right content. Each test lets Chrome save to a directory of its own, without asking,
/// and removes the directory when it is done. Chrome only: only its options say where a download goes.
/// </para>
/// <para>
/// The history is read back as the engine stored it, every event with its payload; the graph as a document that stands
/// on its own, in which every node on the screen has its name.
/// </para>
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmRunExportTests
{
	private const string RUN_PATH = "/hubs/default/instances/" + RunFixtures.INSTANCE_ID;
	private const string EXECUTION_ID = "e-1";
	private const string SVG_NAMESPACE = "http://www.w3.org/2000/svg";

	private static readonly By _exportHistory = WasmWorkflowBrowser.Button("Export history (JSON)");
	private static readonly By _exportGraph = WasmWorkflowBrowser.Button("Export graph (SVG)");

	[Theory]
	[InlineData(WorkflowStatus.Completed)]
	[InlineData(WorkflowStatus.Failed)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExportingTheHistory_SavesEveryEventOfTheExecutionWithItsPayload(WorkflowStatus status)
	{
		string directory = NewDownloadDirectory();

		try
		{
			using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(status), new FakeWorkflowClient());
			using WasmWorkflowBrowser page = new(host.BaseAddress, downloadDirectory: directory);
			page.Open(RUN_PATH);
			page.WaitForInteractiveGraph();
			// Offered once the history is read; clicked once, since each click saves another file.
			page.WaitUntil(() => page.IsEnabled(_exportHistory), "the export of the history to be offered");

			page.Click(_exportHistory);

			string path = page.WaitForDownload(directory, "-history.json");
			Assert.Equal($"workflow-{RunFixtures.INSTANCE_ID}-{EXECUTION_ID}-history.json", Path.GetFileName(path));
			Assert.Single(Directory.GetFiles(directory));
			AssertHistory(path, RunFixtures.History(status));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ExportingTheGraph_SavesADocumentOfItsOwnWithTheNameOfEveryNodeOnScreen()
	{
		string directory = NewDownloadDirectory();

		try
		{
			using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
			using WasmWorkflowBrowser page = new(host.BaseAddress, downloadDirectory: directory);
			page.Open(RUN_PATH);
			page.WaitForInteractiveGraph();
			page.WaitUntil(() => page.IsEnabled(_exportGraph), "the export of the graph to be offered");
			List<NodeOnScreen> nodes = NodesOnScreen(page);
			Assert.NotEmpty(nodes);

			page.Click(_exportGraph);

			string path = page.WaitForDownload(directory, "-graph.svg");
			Assert.Equal($"workflow-{RunFixtures.INSTANCE_ID}-{EXECUTION_ID}-graph.svg", Path.GetFileName(path));
			Assert.Single(Directory.GetFiles(directory));
			AssertGraph(path, nodes);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	private static string NewDownloadDirectory()
	{
		string directory = Path.Combine(Path.GetTempPath(), $"workflow-export-{Guid.NewGuid():N}");
		Directory.CreateDirectory(directory);

		return directory;
	}

	private static void AssertHistory(string path, IReadOnlyList<WorkflowHistoryEnvelope> expected)
	{
		using JsonDocument exported = JsonDocument.Parse(File.ReadAllText(path));
		JsonElement root = exported.RootElement;

		Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("taskHub").GetString()));
		Assert.Equal(RunFixtures.INSTANCE_ID, root.GetProperty("instanceId").GetString());
		Assert.Equal(EXECUTION_ID, root.GetProperty("executionId").GetString());

		JsonElement events = root.GetProperty("events");
		Assert.Equal(expected.Count, events.GetArrayLength());

		for (int index = 0; index < expected.Count; index++)
		{
			WorkflowHistoryEnvelope row = expected[index];
			JsonElement entry = events[index];
			JsonNode stored = JsonNode.Parse(row.Payload)!;

			Assert.Equal(row.SequenceNumber, entry.GetProperty("sequenceNumber").GetInt64());
			Assert.Equal((string?)stored["eventType"], entry.GetProperty("eventType").GetString());
			// The payload is the record that the engine stored, whole: its input, result and failure included.
			JsonNode exportedRecord = JsonNode.Parse(entry.GetProperty("raw").GetRawText())!;
			Assert.True(
				JsonNode.DeepEquals(stored, exportedRecord),
				$"Event {row.SequenceNumber} was exported as {exportedRecord.ToJsonString()}, not as it was stored: {stored.ToJsonString()}.");
		}
	}

	private static void AssertGraph(string path, List<NodeOnScreen> nodes)
	{
		XmlDocument document = new() { XmlResolver = null };
		using (XmlReader reader = XmlReader.Create(path, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
		{
			// A document that is not well-formed, or that has a doctype, does not load.
			document.Load(reader);
		}

		XmlNamespaceManager ns = new(document.NameTable);
		ns.AddNamespace("s", SVG_NAMESPACE);
		XmlElement root = document.DocumentElement!;

		Assert.Equal("svg", root.LocalName);
		Assert.Equal(SVG_NAMESPACE, root.NamespaceURI);
		Assert.True(int.Parse(root.GetAttribute("width"), CultureInfo.InvariantCulture) > 0);
		Assert.True(int.Parse(root.GetAttribute("height"), CultureInfo.InvariantCulture) > 0);
		Assert.Equal($"{RunFixtures.WORKFLOW_NAME} run of {RunFixtures.INSTANCE_ID}", root.SelectSingleNode("s:title", ns)!.InnerText);

		// It stands on its own: nothing in it runs, is styled from outside or is fetched from elsewhere.
		Assert.Empty(root.SelectNodes("//s:script | //s:style | //s:foreignObject | //s:image | //s:use | //s:a", ns)!.Cast<XmlNode>());
		Assert.Empty(root.SelectNodes("//@*[local-name()='href']", ns)!.Cast<XmlNode>());

		HashSet<string> titles = [.. root.SelectNodes("//s:svg/s:title", ns)!.Cast<XmlNode>().Select(static title => title.InnerText)];
		HashSet<string> texts = [.. root.SelectNodes("//s:svg/s:text", ns)!.Cast<XmlNode>().Select(static text => text.InnerText)];

		// One drawn node for each on the screen, each with the name that the screen gives it and the two lines it shows.
		Assert.Equal(nodes.Count, root.SelectNodes("//s:svg[s:rect]", ns)!.Count);

		foreach (NodeOnScreen node in nodes)
		{
			Assert.Contains(node.Name, titles);
			Assert.Contains(node.Title, texts);
			Assert.Contains(node.Detail, texts);
		}
	}

	private static List<NodeOnScreen> NodesOnScreen(WasmWorkflowBrowser page)
	{
		string json = (string)page.Script(
			"""
			return JSON.stringify([...document.querySelectorAll('[data-testid=wf-graph-node]')].map(node => ({
				name: node.closest('[role=group]').getAttribute('aria-label'),
				title: node.querySelector('.wf-graph-node-title').textContent.trim(),
				detail: node.querySelector('.wf-graph-node-detail').textContent.trim()
			})));
			""")!;
		using JsonDocument document = JsonDocument.Parse(json);

		return [.. document.RootElement.EnumerateArray().Select(static node => new NodeOnScreen(
			node.GetProperty("name").GetString()!,
			node.GetProperty("title").GetString()!,
			node.GetProperty("detail").GetString()!))];
	}

	private sealed record NodeOnScreen(string Name, string Title, string Detail);
}
