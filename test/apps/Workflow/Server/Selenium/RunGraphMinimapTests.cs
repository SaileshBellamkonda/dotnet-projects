// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// The minimap of the run graph, whose frame shows which part of the graph the view holds: it follows panning with the
/// keyboard and the pointer, and zooming, and what it frames is what the view shows.
/// </summary>
/// <remarks>
/// <para>
/// The state of the view is read from the page: the transform of the canvas, and the frame the minimap draws, which is
/// converted from the pixels of the minimap into the units of the graph by what it draws for the first node. The minimap
/// cuts the frame at its own edges, so a test that compares two frames first enlarges the graph until the view lies inside
/// the minimap. Pan and zoom are real input of the browser here.
/// </para>
/// <para>
/// The numbers are compared with a tolerance of a pixel or two: the page lays the graph out in fractions of a pixel, and
/// the browser moves the pointer in whole ones. Chrome only.
/// </para>
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class RunGraphMinimapTests
{
	private const string RUN_PATH = "/hubs/default/instances/" + RunFixtures.INSTANCE_ID;
	private const double TOLERANCE = 1.5;
	// More than it takes to reach the largest scale, so that the graph is as large as it gets however narrow the view.
	private const int ZOOM_TO_THE_LIMIT = 6;
	// Enough for the view, and the moves of these tests, to lie inside the minimap.
	private const int ZOOM_INSIDE_THE_MINIMAP = 5;
	private const int PAN_PRESSES = 12;
	// One step of the view, and a pointer that is not at its middle.
	private const double LARGEST_STEP = 1.2;
	private const int POINTER_X = 60;
	private const int POINTER_Y = 40;

	private static readonly By _zoomIn = By.CssSelector("[data-testid='wf-graph-zoom-in']");
	private static readonly By _zoomOut = By.CssSelector("[data-testid='wf-graph-zoom-out']");
	private static readonly By _fit = By.CssSelector("[data-testid='wf-graph-fit']");
	private static readonly By _viewport = By.CssSelector("[data-testid='wf-graph-viewport']");

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Zooming_ScalesTheFrameOfTheMinimapAroundTheMiddleOfTheView()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		GraphView initial = ZoomInsideTheMinimap(page);

		// One click each: a zoom compounds, so a click is never repeated.
		GraphView zoomedIn = Moved(page, () => page.Click(_zoomIn));

		Assert.True(zoomedIn.Scale > initial.Scale, "Zooming in did not enlarge the graph.");
		AssertFrameScaledBy(initial, zoomedIn);
		Assert.True(zoomedIn.Width < initial.Width && zoomedIn.Height < initial.Height, "The frame did not shrink when the graph was enlarged.");
		AssertSameMiddle(initial, zoomedIn);

		_ = Moved(page, () => page.Click(_zoomOut));
		GraphView zoomedOut = Moved(page, () => page.Click(_zoomOut));

		Assert.True(zoomedOut.Scale < initial.Scale, "Zooming out twice did not shrink the graph below where it started.");
		AssertFrameScaledBy(initial, zoomedOut);
		Assert.True(zoomedOut.Width > initial.Width && zoomedOut.Height > initial.Height, "The frame did not grow when the graph was shrunk.");
		AssertSameMiddle(initial, zoomedOut);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PanningWithTheKeyboard_MovesTheFrameOfTheMinimapTheOtherWayAsTheGraph()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		GraphView initial = ZoomInsideTheMinimap(page);
		page.TabTo(_viewport, "the view of the graph");

		// The arrow keys move the graph the way they point, so the frame, which is the view, goes the other way.
		GraphView right = Moved(page, () => page.Press(Keys.ArrowRight));

		Assert.True(right.TranslateX < initial.TranslateX, "ArrowRight did not move the graph to the right of the view.");
		Assert.True(right.X > initial.X + TOLERANCE, "The frame did not move right when the view moved right over the graph.");
		Assert.Equal(initial.Y, right.Y, TOLERANCE);
		Assert.Equal(initial.Width, right.Width, TOLERANCE);
		Assert.Equal(initial.Height, right.Height, TOLERANCE);
		Assert.Equal(-(right.TranslateX - initial.TranslateX) / initial.Scale, right.X - initial.X, TOLERANCE);

		GraphView down = Moved(page, () => page.Press(Keys.ArrowDown));

		Assert.True(down.Y > right.Y + TOLERANCE, "The frame did not move down when the view moved down over the graph.");
		Assert.Equal(right.X, down.X, TOLERANCE);

		_ = Moved(page, () => page.Press(Keys.ArrowLeft));
		GraphView back = Moved(page, () => page.Press(Keys.ArrowUp));

		Assert.Equal(initial.X, back.X, TOLERANCE);
		Assert.Equal(initial.Y, back.Y, TOLERANCE);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void PanningWithThePointer_MovesTheFrameOfTheMinimapByTheDistanceInTheUnitsOfTheGraph()
	{
		const int DragX = 90;
		const int DragY = 30;

		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		GraphView initial = ZoomInsideTheMinimap(page);
		(int pressX, int pressY) = EmptyPlaceOfTheView(page);

		// A graph that is dragged to the right shows more of what lies to its left: the frame moves left.
		GraphView dragged = Moved(page, () => page.Drag(pressX, pressY, DragX, DragY));

		Assert.Equal(initial.X - (DragX / initial.Scale), dragged.X, TOLERANCE);
		Assert.Equal(initial.Y - (DragY / initial.Scale), dragged.Y, TOLERANCE);
		Assert.Equal(initial.Width, dragged.Width, TOLERANCE);
		Assert.Equal(initial.Height, dragged.Height, TOLERANCE);
		Assert.Equal(DragX, dragged.TranslateX - initial.TranslateX, TOLERANCE);
		Assert.Equal(DragY, dragged.TranslateY - initial.TranslateY, TOLERANCE);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheFrameOfTheMinimap_EnclosesTheStepsThatTheViewShows()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		_ = SettledView(page);

		// Fitted, the whole graph is in view and in the frame.
		AssertFrameEnclosesWhatTheViewShows(page, fitted: true);

		// Enlarged to the limit, only part of the graph is in view. The frame has to enclose the same steps, which the page
		// itself shows by where each one is on the screen, not by the numbers of the frame.
		for (int click = 0; click < ZOOM_TO_THE_LIMIT; click++)
		{
			_ = Moved(page, () => page.Click(_zoomIn));
		}

		AssertFrameEnclosesWhatTheViewShows(page, fitted: false);

		// And once the view has moved on, the steps in it are others.
		List<string> before = [.. StepsInView(page).Where(static step => step.TouchesScreen).Select(static step => step.Id)];
		page.TabTo(_viewport, "the view of the graph");
		for (int press = 0; press < PAN_PRESSES; press++)
		{
			_ = Moved(page, () => page.Press(Keys.ArrowRight));
		}

		AssertFrameEnclosesWhatTheViewShows(page, fitted: false);
		Assert.NotEqual(before, StepsInView(page).Where(static step => step.TouchesScreen).Select(static step => step.Id));

		_ = Moved(page, () => page.Click(_fit));
		AssertFrameEnclosesWhatTheViewShows(page, fitted: true);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ClickingAndDraggingTheMinimap_MovesTheView()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		GraphView initial = ZoomInsideTheMinimap(page);
		By lastMark = By.CssSelector("[data-testid='wf-graph-minimap'] svg rect:not([fill='none']):nth-of-type(4)");

		GraphView clicked = Moved(page, () => page.Click(lastMark));

		Assert.True(clicked.X > initial.X + TOLERANCE, "Clicking the last node of the minimap did not move the view towards it.");
		Assert.Equal(initial.Scale, clicked.Scale, 3);

		GraphView dragged = Moved(page, () => page.DragFrom(lastMark, -40, 0));

		Assert.True(dragged.X < clicked.X - TOLERANCE, "Dragging to the left on the minimap did not move the view to the left.");
		Assert.Equal(initial.Scale, dragged.Scale, 3);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheWheel_ZoomsOnlyWhileControlIsHeld()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		_ = SettledView(page);
		page.Script("document.querySelector('[data-testid=wf-graph-viewport]').scrollIntoView({ block: 'center' });");
		GraphView initial = SettledView(page);
		double scrolled = page.ScrollTop;

		page.Wheel(_viewport, -120, control: false);

		page.WaitUntil(() => page.ScrollTop < scrolled, "a plain wheel over the graph to scroll the page");
		Assert.Equal(initial, SettledView(page));

		GraphView zoomed = Moved(page, () => page.Wheel(_viewport, -120, control: true));

		Assert.True(zoomed.Scale > initial.Scale, "The wheel with Control held did not enlarge the graph.");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ABurstOfWheelEvents_ZoomsOneStepAboutThePointer()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		GraphView initial = SettledView(page);
		(double beforeX, double beforeY) = UnderThePointer(initial);

		// What a pinch on a trackpad sends: many events before the page draws again.
		GraphView zoomed = Moved(page, () => WheelAtThePointer(page, deltaY: -100, events: 30));

		Assert.Equal(initial.Scale * LARGEST_STEP, zoomed.Scale, 3);
		(double afterX, double afterY) = UnderThePointer(zoomed);
		Assert.Equal(beforeX, afterX, TOLERANCE);
		Assert.Equal(beforeY, afterY, TOLERANCE);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ASmallPinch_ZoomsASmallStep_AndASidewaysWheelZoomsNothing()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		page.Open(RUN_PATH);
		page.WaitForInteractiveGraph();
		GraphView initial = SettledView(page);

		WheelAtThePointer(page, deltaY: 0, events: 1);

		Assert.Equal(initial, SettledView(page));

		GraphView pinched = Moved(page, () => WheelAtThePointer(page, deltaY: -2, events: 1));

		Assert.InRange(pinched.Scale / initial.Scale, 1.001, 1.05);
	}

	// Sends wheel events with Control held, all in one go, at a point of the view away from its middle.
	private static void WheelAtThePointer(WorkflowBrowser page, int deltaY, int events)
		=> page.Script(
			$$"""
			const viewport = document.querySelector('[data-testid=wf-graph-viewport]');
			const pane = viewport.querySelector('[data-slot=flow-pane]');
			const box = pane.getBoundingClientRect();
			for (let sent = 0; sent < {{events.ToString(CultureInfo.InvariantCulture)}}; sent++) {
				pane.dispatchEvent(new WheelEvent('wheel', {
					bubbles: true, cancelable: true, ctrlKey: true, deltaY: {{deltaY.ToString(CultureInfo.InvariantCulture)}},
					clientX: box.left + {{POINTER_X.ToString(CultureInfo.InvariantCulture)}}, clientY: box.top + {{POINTER_Y.ToString(CultureInfo.InvariantCulture)}}
				}));
			}
			""");

	// The point of the graph under the pointer of these tests, in the units of the graph.
	private static (double X, double Y) UnderThePointer(GraphView view)
		=> ((POINTER_X - view.TranslateX) / view.Scale, (POINTER_Y - view.TranslateY) / view.Scale);

	private static void AssertFrameScaledBy(GraphView before, GraphView after)
	{
		// The graph is enlarged by a factor, so the part of it that the view holds is smaller by the same.
		double factor = after.Scale / before.Scale;

		Assert.Equal(before.Width / factor, after.Width, TOLERANCE);
		Assert.Equal(before.Height / factor, after.Height, TOLERANCE);
	}

	private static void AssertSameMiddle(GraphView before, GraphView after)
	{
		Assert.Equal(before.X + (before.Width / 2), after.X + (after.Width / 2), TOLERANCE);
		Assert.Equal(before.Y + (before.Height / 2), after.Y + (after.Height / 2), TOLERANCE);
	}

	// The frame and the view agree on each step, both on whether it is wholly in and on whether any of it is.
	private static void AssertFrameEnclosesWhatTheViewShows(WorkflowBrowser page, bool fitted)
	{
		List<StepInView> steps = StepsInView(page);

		Assert.NotEmpty(steps);
		Assert.All(
			steps,
			step =>
			{
				Assert.True(
					step.InFrame == step.OnScreen,
					$"Step {step.Id} is {(step.OnScreen ? "wholly in" : "not wholly in")} the view but {(step.InFrame ? "wholly in" : "not wholly in")} the frame of the minimap.");
				Assert.True(
					step.TouchesFrame == step.TouchesScreen,
					$"Step {step.Id} is {(step.TouchesScreen ? "in" : "out of")} the view but {(step.TouchesFrame ? "in" : "out of")} the frame of the minimap.");
			});

		if (fitted)
		{
			Assert.All(steps, static step => Assert.True(step.OnScreen, $"Step {step.Id} is not wholly in the view of a graph that is fitted."));
		}
		else
		{
			// The check is empty unless the view holds some of the graph and leaves some of it out.
			Assert.Contains(steps, static step => !step.TouchesScreen);
			Assert.Contains(steps, static step => step.TouchesScreen);
		}
	}

	// A point of the view where a press starts a drag: not on a step, which would select it instead.
	private static (int X, int Y) EmptyPlaceOfTheView(WorkflowBrowser page)
	{
		double[] place = [.. ((IEnumerable<object>)page.Script(
			"""
			const viewport = document.querySelector('[data-testid=wf-graph-viewport]');
			// Below the fold a point is not on the page the pointer can reach.
			viewport.scrollIntoView({ block: 'center' });
			const frame = viewport.getBoundingClientRect();
			const x = Math.round((frame.left + frame.right) / 2);
			const y = Math.round(frame.bottom - 25);
			const reached = document.elementFromPoint(x, y);
			return reached !== null && reached.closest('[data-testid=wf-graph-viewport]') !== null && reached.closest('[data-flow-node], [data-testid=wf-graph-minimap]') === null ? [x, y] : [];
			""")!).Select(static value => Convert.ToDouble(value, CultureInfo.InvariantCulture))];

		Assert.Equal(2, place.Length);

		return ((int)place[0], (int)place[1]);
	}

	// A move or a zoom is carried out by the page after the input, so the view is read once it has changed and stays.
	private static GraphView Moved(WorkflowBrowser page, Action act)
	{
		GraphView before = SettledView(page);
		act();
		page.WaitUntil(() => ReadView(page) != before, "the view of the graph to move");

		return SettledView(page);
	}

	private static GraphView ZoomInsideTheMinimap(WorkflowBrowser page)
	{
		for (int click = 0; click < ZOOM_INSIDE_THE_MINIMAP; click++)
		{
			_ = Moved(page, () => page.Click(_zoomIn));
		}

		return SettledView(page);
	}

	private static GraphView SettledView(WorkflowBrowser page)
	{
		// The graph is fitted again by the page until the first pan or zoom, so the view is read until it stays.
		GraphView previous = ReadView(page);
		page.WaitUntil(
			() =>
			{
				GraphView current = ReadView(page);
				bool settled = current == previous;
				previous = current;

				return settled;
			},
			"the view of the graph to settle");

		return previous;
	}

	private static GraphView ReadView(WorkflowBrowser page)
	{
		string json = (string)page.Script(
			"""
			const map = document.querySelector('[data-testid=wf-graph-minimap] svg');
			const frame = map.querySelector('rect[fill=none]');
			const mark = map.querySelector('rect:not([fill=none])');
			const node = document.querySelector('[data-testid=wf-graph-viewport] [data-flow-node]');
			const pan = node.parentElement.parentElement;
			const transform = /translate\(([^p]+)px, ([^p]+)px\) scale\(([^)]+)\)/.exec(pan.style.transform);
			const unit = Number(mark.getAttribute('width')) / node.offsetWidth;
			const originX = Number(mark.getAttribute('x')) - Number(node.dataset.x) * unit;
			const originY = Number(mark.getAttribute('y')) - Number(node.dataset.y) * unit;
			return JSON.stringify({
				x: String((Number(frame.getAttribute('x')) - originX) / unit),
				y: String((Number(frame.getAttribute('y')) - originY) / unit),
				width: String(Number(frame.getAttribute('width')) / unit),
				height: String(Number(frame.getAttribute('height')) / unit),
				translateX: transform[1],
				translateY: transform[2],
				scale: transform[3]
			});
			""")!;
		using JsonDocument document = JsonDocument.Parse(json);
		JsonElement root = document.RootElement;

		return new GraphView(
			Number(root, "x"),
			Number(root, "y"),
			Number(root, "width"),
			Number(root, "height"),
			Number(root, "translateX"),
			Number(root, "translateY"),
			Number(root, "scale"));
	}

	private static List<StepInView> StepsInView(WorkflowBrowser page)
	{
		string json = (string)page.Script(
			"""
			const map = document.querySelector('[data-testid=wf-graph-minimap] svg');
			const frame = map.querySelector('rect[fill=none]');
			const nodes = [...document.querySelectorAll('[data-testid=wf-graph-viewport] [data-testid=wf-graph-node]')];
			const left = Number(frame.getAttribute('x'));
			const top = Number(frame.getAttribute('y'));
			const right = left + Number(frame.getAttribute('width'));
			const bottom = top + Number(frame.getAttribute('height'));
			const view = document.querySelector('[data-testid=wf-graph-viewport]').getBoundingClientRect();
			// The minimap draws one mark for each node, in the order of the nodes.
			return JSON.stringify([...map.querySelectorAll('rect:not([fill=none])')].map((mark, index) => {
				const x = Number(mark.getAttribute('x'));
				const y = Number(mark.getAttribute('y'));
				const box = nodes[index].getBoundingClientRect();
				const width = Number(mark.getAttribute('width'));
				const height = Number(mark.getAttribute('height'));
				return {
					id: nodes[index].dataset.nodeId,
					inFrame: x >= left && y >= top && x + width <= right && y + height <= bottom,
					onScreen: box.left >= view.left && box.top >= view.top && box.right <= view.right && box.bottom <= view.bottom,
					touchesFrame: x < right && x + width > left && y < bottom && y + height > top,
					touchesScreen: box.left < view.right && box.right > view.left && box.top < view.bottom && box.bottom > view.top
				};
			}));
			""")!;
		using JsonDocument document = JsonDocument.Parse(json);

		return [.. document.RootElement.EnumerateArray().Select(static step => new StepInView(
			step.GetProperty("id").GetString()!,
			step.GetProperty("inFrame").GetBoolean(),
			step.GetProperty("onScreen").GetBoolean(),
			step.GetProperty("touchesFrame").GetBoolean(),
			step.GetProperty("touchesScreen").GetBoolean()))];
	}

	private static double Number(JsonElement element, string name)
		=> double.Parse(element.GetProperty(name).GetString()!, NumberStyles.Float, CultureInfo.InvariantCulture);

	// What the page says of the view: the frame of the minimap, in the units of the graph, and the transform of the graph.
	private sealed record GraphView(double X, double Y, double Width, double Height, double TranslateX, double TranslateY, double Scale);

	private sealed record StepInView(string Id, bool InFrame, bool OnScreen, bool TouchesFrame, bool TouchesScreen);
}
