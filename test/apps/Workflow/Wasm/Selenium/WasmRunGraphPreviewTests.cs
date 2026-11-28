// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Wasm.Selenium;

/// <summary>
/// The preview that hovering or focusing a step of the run graph shows, held to what WCAG 1.4.13 asks of content that
/// appears on hover or focus: it can be dismissed without moving the pointer or the focus, the pointer can move onto it,
/// and it stays until the pointer or the focus leaves or it is dismissed.
/// The screens run in the browser here, in the WebAssembly render mode.
/// </summary>
/// <remarks>
/// The preview is drawn by the style sheet and dismissed by the script beside the graph, so only a browser that hovers,
/// focuses and lays the page out can show that the three properties hold together. Chrome only: the pointer is moved with
/// the browser's own input events, which every browser makes alike.
/// </remarks>
[Collection(nameof(WasmSeleniumCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class WasmRunGraphPreviewTests
{
	private const string RUN_PATH = "/hubs/default/instances/" + RunFixtures.INSTANCE_ID;
	private const string CHARGE = "Step Charge, completed";
	private const int STAY_MILLISECONDS = 3000;
	private const int STAY_POLL_MILLISECONDS = 250;
	private const int POINTER_STEP = 2;

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void HoveringAStep_ShowsItsPreview_UntilThePointerLeaves()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		By preview = page.PreviewOf(CHARGE);
		Assert.False(page.IsShown(preview), "A preview is shown before anything is hovered.");

		page.Hover(WasmWorkflowBrowser.GraphNode(CHARGE));

		page.WaitUntil(() => page.IsShown(preview), "the preview of the hovered step");
		string text = page.Text(preview);
		Assert.Contains(CHARGE, text, StringComparison.Ordinal);
		Assert.Contains(RunFixtures.CHARGE_INPUT, text, StringComparison.Ordinal);
		// Persistent: no timer takes it away while the pointer stays.
		AssertStaysShown(page, preview, "the pointer stayed on the step");

		page.Hover(By.CssSelector("[data-testid='wf-graph-legend']"));

		page.WaitUntil(() => !page.IsShown(preview), "the preview to go once the pointer left the step");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ThePointer_MovesFromAStepOntoItsPreview_WithoutThePreviewGoing()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		By preview = page.PreviewOf(CHARGE);
		page.Hover(WasmWorkflowBrowser.GraphNode(CHARGE));
		page.WaitUntil(() => page.IsShown(preview), "the preview of the hovered step");

		// The preview may open below the step or above it, so the way to it is read from where the two are.
		double[] box = Geometry(page);
		double nodeCentreX = (box[0] + box[2]) / 2;
		double nodeCentreY = (box[1] + box[3]) / 2;
		double cardCentreY = (box[5] + box[7]) / 2;
		Assert.InRange(nodeCentreX, box[4], box[6]);
		RecordVisibilityOnEveryPointerMove(page);

		// A small step at a time, so that a gap between the step and its preview of any size is crossed by one of them, and
		// the pointer is seen to leave the preview wherever it would.
		int direction = Math.Sign(cardCentreY - nodeCentreY);
		int steps = (int)Math.Ceiling(Math.Abs(cardCentreY - nodeCentreY) / POINTER_STEP);
		Assert.True(steps > 0, "The preview lies over the step.");

		for (int step = 1; step <= steps; step++)
		{
			page.MovePointerBy(0, direction * POINTER_STEP);

			Assert.True(
				page.IsShown(preview),
				string.Create(
					CultureInfo.InvariantCulture,
					$"The preview was gone after {step} of {steps} steps from the step to the preview, with the pointer {step * POINTER_STEP} pixels from the middle of the step. The step was at left, top, right, bottom {string.Join(", ", box[..4])}, the preview at {string.Join(", ", box[4..])}."));
		}

		Assert.True(IsOverPreview(page, nodeCentreX, cardCentreY), "The pointer did not end on the preview.");
		Assert.True(page.IsHovered(WasmWorkflowBrowser.GraphNode(CHARGE)), "The step that holds the preview is not hovered with the pointer on the preview.");
		IReadOnlyList<string> seen = VisibilityOnEveryPointerMove(page);
		Assert.NotEmpty(seen);
		Assert.All(seen, static visibility => Assert.Equal("visible", visibility));
		AssertStaysShown(page, preview, "the pointer rested on the preview");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Escape_DismissesThePreviewOfAHoveredStep_WithoutMovingThePointer()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		By preview = page.PreviewOf(CHARGE);
		page.Hover(WasmWorkflowBrowser.GraphNode(CHARGE));
		page.WaitUntil(() => page.IsShown(preview), "the preview of the hovered step");

		page.Press(Keys.Escape);

		page.WaitUntil(() => !page.IsShown(preview), "Escape to dismiss the preview");
		// The pointer is where it was, and the preview stays dismissed for as long as it is.
		Assert.True(page.IsHovered(WasmWorkflowBrowser.GraphNode(CHARGE)), "Escape moved the pointer off the step.");
		AssertStaysHidden(page, preview, "the pointer stayed on the step after Escape");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Escape_DismissesThePreview_WhileThePointerIsOnIt()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		By preview = page.PreviewOf(CHARGE);
		page.Hover(WasmWorkflowBrowser.GraphNode(CHARGE));
		page.WaitUntil(() => page.IsShown(preview), "the preview of the hovered step");
		double[] box = Geometry(page);
		double nodeCentreX = (box[0] + box[2]) / 2;
		double cardCentreY = (box[5] + box[7]) / 2;
		page.MovePointerBy(0, (int)Math.Round(cardCentreY - ((box[1] + box[3]) / 2)));
		Assert.True(IsOverPreview(page, nodeCentreX, cardCentreY), "The pointer did not reach the preview.");

		page.Press(Keys.Escape);

		page.WaitUntil(() => !page.IsShown(preview), "Escape to dismiss the preview the pointer is on");
		AssertStaysHidden(page, preview, "the pointer stayed where the preview was after Escape");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void FocusingAStep_ShowsItsPreview_UntilTheFocusLeaves()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		By preview = page.PreviewOf(CHARGE);
		Assert.False(page.IsShown(preview), "A preview is shown before anything has the focus.");

		// Tab is what gives the keyboard focus that the preview follows; a click focuses without it.
		page.TabTo(WasmWorkflowBrowser.GraphNode(CHARGE), "the Charge node");

		page.WaitUntil(() => page.IsShown(preview), "the preview of the focused step");
		string text = page.Text(preview);
		Assert.Contains(CHARGE, text, StringComparison.Ordinal);
		Assert.Contains(RunFixtures.CHARGE_INPUT, text, StringComparison.Ordinal);
		AssertStaysShown(page, preview, "the focus stayed on the step");

		page.Press(Keys.Tab);

		Assert.NotEqual(CHARGE, page.ActiveElement.GetDomAttribute("aria-label"));
		page.WaitUntil(() => !page.IsShown(preview), "the preview to go once the focus left the step");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Escape_DismissesThePreviewOfAFocusedStep_WithoutMovingTheFocus()
	{
		using WasmWorkflowHost host = WasmWorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WasmWorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		By preview = page.PreviewOf(CHARGE);
		page.TabTo(WasmWorkflowBrowser.GraphNode(CHARGE), "the Charge node");
		page.WaitUntil(() => page.IsShown(preview), "the preview of the focused step");

		page.Press(Keys.Escape);

		page.WaitUntil(() => !page.IsShown(preview), "Escape to dismiss the preview");
		Assert.Equal(CHARGE, page.ActiveElement.GetDomAttribute("aria-label"));
		AssertStaysHidden(page, preview, "the focus stayed on the step after Escape");
	}

	// The step's box and the preview card's box, in CSS pixels of the window: left, top, right, bottom of each.
	private static double[] Geometry(WasmWorkflowBrowser page)
		=> [.. ((IEnumerable<object>)page.Script(
			"""
			const host = [...document.querySelectorAll('[data-testid=wf-graph-viewport] [role=group][aria-label]')].find(candidate => candidate.getAttribute('aria-label') === arguments[0]);
			const step = host.getBoundingClientRect();
			const card = host.querySelector('.wf-graph-preview-card').getBoundingClientRect();
			return [step.left, step.top, step.right, step.bottom, card.left, card.top, card.right, card.bottom];
			""",
			CHARGE)!).Select(static value => Convert.ToDouble(value, CultureInfo.InvariantCulture))];

	private static bool IsOverPreview(WasmWorkflowBrowser page, double x, double y)
		=> (bool)page.Script(
			"""
			const reached = document.elementFromPoint(arguments[0], arguments[1]);
			return reached !== null && reached.closest('.wf-graph-preview') !== null;
			""",
			x,
			y)!;

	// What the style sheet makes of the preview at the moment of each move of the pointer, which no wait between two
	// commands of the test could catch.
	private static void RecordVisibilityOnEveryPointerMove(WasmWorkflowBrowser page)
		=> page.Script(
			"""
			const host = [...document.querySelectorAll('[data-testid=wf-graph-viewport] [role=group][aria-label]')].find(candidate => candidate.getAttribute('aria-label') === arguments[0]);
			const preview = host.querySelector('.wf-graph-preview');
			window.wfPreviewSeen = [];
			document.addEventListener('mousemove', () => window.wfPreviewSeen.push(getComputedStyle(preview).visibility), true);
			""",
			CHARGE);

	private static List<string> VisibilityOnEveryPointerMove(WasmWorkflowBrowser page)
		=> [.. ((IEnumerable<object>)page.Script("return window.wfPreviewSeen;")!).Select(static value => Convert.ToString(value, CultureInfo.InvariantCulture)!)];

	private static void AssertStaysShown(WasmWorkflowBrowser page, By preview, string when)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();

		while (stopwatch.ElapsedMilliseconds < STAY_MILLISECONDS)
		{
			Assert.True(page.IsShown(preview), $"The preview went after {stopwatch.ElapsedMilliseconds} ms although {when}.");
			Thread.Sleep(STAY_POLL_MILLISECONDS);
		}
	}

	private static void AssertStaysHidden(WasmWorkflowBrowser page, By preview, string when)
	{
		Stopwatch stopwatch = Stopwatch.StartNew();

		while (stopwatch.ElapsedMilliseconds < STAY_MILLISECONDS)
		{
			Assert.False(page.IsShown(preview), $"The preview came back after {stopwatch.ElapsedMilliseconds} ms although {when}.");
			Thread.Sleep(STAY_POLL_MILLISECONDS);
		}
	}
}
