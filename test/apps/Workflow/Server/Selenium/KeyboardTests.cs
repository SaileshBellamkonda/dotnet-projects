// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Workflow.Server.Selenium;

/// <summary>
/// Uses the screens with the keyboard alone: the navigation, the graph of a run, a control action with its confirmation
/// and a bulk action on the list.
/// </summary>
/// <remarks>
/// Only a real browser has a Tab key and a focus order to traverse, so only a real browser can prove that a control is
/// reached and activated without a pointer. No pointer is used below, except to start with a page. Chrome only: the focus
/// order is the order of the markup, which Blazor renders the same in every browser.
/// </remarks>
[Collection(nameof(SeleniumWorkflowCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class KeyboardTests
{
	private const string MAIN_ID = "ui-main";
	private const string CHARGE = "Step Charge, completed";

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheNavigation_LeadsToThePagesWithTheKeyboardAlone()
	{
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore { QueryResult = new WorkflowQueryResult { Instances = [] } },
			new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);

		// The root address leads through the shell's start page and the entry page to the dashboard of the hub.
		page.Open("/");
		page.WaitForHeading("Dashboard");
		Assert.True(page.IsAt("/hubs/default"));
		// Keys mean something to the skip link only once the page is interactive; before that it is a plain link.
		page.WaitUntilInteractive();

		// The skip link comes first, and puts the focus on the content.
		page.TabTo(static element => HasClass(element, "ui-shell-skip"), "the skip link");
		page.Press(Keys.Enter);
		page.WaitUntil(() => string.Equals(page.ActiveElement.GetDomAttribute("id"), MAIN_ID, StringComparison.Ordinal), "the focus on the content");

		page.TabToAndPress(WorkflowBrowser.NavigationLinkTo("hubs/default/instances"), "the navigation entry of the instances", Keys.Enter);
		page.WaitForHeading("Workflows");
		Assert.True(page.IsAt("/hubs/default/instances"));

		page.TabToAndPress(WorkflowBrowser.LinkTo("hubs/default/start"), "the link that starts a workflow", Keys.Enter);
		page.WaitForHeading("Start workflow");
		Assert.True(page.IsAt("/hubs/default/start"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ADropDown_OpensAndChoosesWithEnterAndTheSpaceBar()
	{
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore { QueryResult = new WorkflowQueryResult { Instances = [] } },
			new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		By status = By.CssSelector("[data-testid='wf-filter-status']");
		By list = By.CssSelector("[role='listbox']");

		page.Open("/hubs/default/instances");
		page.WaitForHeading("Workflows");
		page.WaitUntilInteractive();
		page.TabTo(status, "the filter of the status");

		foreach (string key in new[] { Keys.Enter, Keys.Space })
		{
			string before = page.Text(status);

			page.Press(key);
			page.WaitUntil(() => page.IsShown(list) && InTheList(page), "the key to open the list");
			// The list starts on the chosen entry, so one step down is another one.
			page.Press(Keys.ArrowDown);
			page.Press(key);

			page.WaitUntil(
				() => !page.IsShown(list) && !string.Equals(page.Text(status), before, StringComparison.Ordinal),
				"the key to choose the next entry and close the list");
			page.WaitUntil(() => IsOn(page, "wf-filter-status"), "the focus back on the drop-down");
		}

		// A disabled drop-down takes neither the focus nor a key, so it stays closed: without an instance id there is nothing
		// to replace.
		page.Open("/hubs/default/start");
		page.WaitForHeading("Start workflow");
		page.WaitUntilInteractive();
		page.WaitUntil(() => page.IsShown(By.CssSelector("[data-testid='wf-start-reuse']:disabled")), "the disabled drop-down");
		// The focus is dropped first, so that the keys reach nothing else if the drop-down does not take it.
		page.Script("document.activeElement.blur(); document.querySelector('[data-testid=wf-start-reuse]').focus();");
		Assert.False(IsOn(page, "wf-start-reuse"));
		page.Press(Keys.Enter);
		page.Press(Keys.Space);
		Assert.True(page.IsShown(By.CssSelector("[data-testid='wf-start-reuse'][aria-expanded='false']")));
	}

	private static bool InTheList(WorkflowBrowser page) => string.Equals(page.ActiveElement.GetDomAttribute("role"), "listbox", StringComparison.Ordinal);

	private static bool IsOn(WorkflowBrowser page, string testId) => string.Equals(page.ActiveElement.GetDomAttribute("data-testid"), testId, StringComparison.Ordinal);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRunGraph_SelectsAndClosesAStepWithTheKeyboardAlone()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);

		// A finished run does not read again by itself, so nothing is drawn anew under the focus.
		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		page.WaitForInteractiveGraph();

		// Every node takes the focus: Tab reaches it, Enter selects it and opens the panel of the step.
		page.TabToAndPress(WorkflowBrowser.GraphNode(CHARGE), "the Charge node", Keys.Enter);

		page.WaitUntil(() => page.Text(WorkflowBrowser.StepInput).Contains(RunFixtures.CHARGE_INPUT, StringComparison.Ordinal), "the input of the Charge step");
		page.WaitUntil(() => IsSelected(page, CHARGE), "the name of the Charge node to say that it is selected");
		Assert.Contains("step=5", page.Path, StringComparison.Ordinal);

		page.TabToAndPress(WorkflowBrowser.CloseStepButton, "the button that closes the panel", Keys.Enter);

		page.WaitUntil(() => !page.IsShown(WorkflowBrowser.StepInput), "the panel of the step to close");
		Assert.DoesNotContain("step=", page.Path, StringComparison.Ordinal);
		page.WaitUntil(() => !IsSelected(page, CHARGE), "the name of the Charge node to no longer say that it is selected");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRunGraph_HasOneTabStopPerNode_ShowsTheFocus_AndSpaceSelects()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		By viewport = By.CssSelector("[data-testid='wf-graph-viewport']");

		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		page.WaitForInteractiveGraph();
		int nodes = Convert.ToInt32(page.Script("return document.querySelectorAll('[data-testid=wf-graph-node]').length;"), CultureInfo.InvariantCulture);

		// The view comes before its nodes, and says which keys it takes.
		page.TabTo(viewport, "the view of the graph");
		Assert.Contains("Arrow keys move the view", ((WebElement)page.ActiveElement).ComputedAccessibleLabel, StringComparison.Ordinal);

		List<string> names = [];
		for (int stop = 0; stop < nodes; stop++)
		{
			page.Press(Keys.Tab);
			names.Add(page.ActiveElement.GetDomAttribute("aria-label") ?? string.Empty);
			Assert.True((bool)page.Script("const style = getComputedStyle(arguments[0]); return style.outlineStyle !== 'none' || style.boxShadow !== 'none';", page.ActiveElement)!, $"'{names[^1]}' shows no focus.");
		}

		Assert.Equal(nodes, names.Distinct(StringComparer.Ordinal).Count());
		Assert.Contains(CHARGE, names);
		page.Press(Keys.Tab);
		Assert.DoesNotContain(page.ActiveElement.GetDomAttribute("aria-label") ?? string.Empty, names);

		page.TabToAndPress(WorkflowBrowser.GraphNode(CHARGE), "the Charge node", Keys.Space);

		page.WaitUntil(() => page.Text(WorkflowBrowser.StepInput).Contains(RunFixtures.CHARGE_INPUT, StringComparison.Ordinal), "the input of the Charge step");
		Assert.True(IsSelected(page, CHARGE));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRunGraph_MovesAndZoomsWithTheKeysOfItsView()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		page.WaitForInteractiveGraph();
		page.TabTo(By.CssSelector("[data-testid='wf-graph-viewport']"), "the view of the graph");
		(double left, double width) = NodeBox(page);

		page.Press(Keys.ArrowRight);
		page.WaitUntil(() => NodeBox(page).Left < left - 10, "the view to move to the right");
		page.Press(Keys.ArrowLeft);
		page.WaitUntil(() => Math.Abs(NodeBox(page).Left - left) < 1, "the view to move back");

		page.Press("+");
		page.WaitUntil(() => NodeBox(page).Width > width + 1, "the view to zoom in");
		// One step at a time: a zoom starts from where the view is once the one before has reached the page.
		page.Press("-");
		page.WaitUntil(() => Math.Abs(NodeBox(page).Width - width) < 1, "the view to zoom back");
		page.Press("-");
		page.WaitUntil(() => NodeBox(page).Width < width - 1, "the view to zoom out");
		page.Press("0");
		page.WaitUntil(() => Math.Abs(NodeBox(page).Width - width) < 1, "the graph to be fitted again");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRunGraph_FindsAStepWithTheKeyboardAlone()
	{
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		page.WaitForInteractiveGraph();

		// The search selects the next node whose title has the text, each time Enter is pressed.
		page.TabTo(static element => HasClass(element, "wf-graph-input"), "the search of the graph");
		page.Press("Reserve");
		page.Press(Keys.Enter);

		page.WaitUntil(() => IsSelected(page, "Step Reserve, completed"), "the Reserve node to be selected");
		Assert.Contains("step=2", page.Path, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheRunGraph_Search_KeepsEveryKeyOfFastTyping()
	{
		const int Attempts = 50;
		By result = By.CssSelector("[data-testid='wf-graph-search-result']");
		using WorkflowHost host = WorkflowHost.Start(RunFixtures.FinishedRun(), new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		page.WaitForInteractiveGraph();
		page.TabTo(static element => HasClass(element, "wf-graph-input"), "the search of the graph");

		// Each key follows the one before as soon as the browser takes it, with no pause for the page to answer. A field that
		// the page writes back to loses a key now and then, not every time, so the word is typed again and again.
		for (int attempt = 1; attempt <= Attempts; attempt++)
		{
			page.Script("const field = document.querySelector('.wf-graph-input'); field.value = ''; field.dispatchEvent(new Event('input', { bubbles: true })); field.focus();");
			page.WaitUntil(() => page.Text(result).Length == 0, "the search to be empty");

			foreach (char key in "Reserve")
			{
				page.Press(key.ToString());
			}

			page.Press(Keys.Enter);

			page.WaitUntil(() => page.Text(result).Length > 0, "the search to answer");
			Assert.True(
				string.Equals(page.Text(result), "Match 1 of 1: Reserve.", StringComparison.Ordinal),
				string.Create(CultureInfo.InvariantCulture, $"Attempt {attempt}: the search answered '{page.Text(result)}' to 'Reserve'."));
		}
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheShortcutOfThePalette_DoesNothingWhileAConfirmationIsOpen()
	{
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running), History = RunFixtures.History(ending: null) },
			new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		page.WaitForInteractiveGraph();
		page.WaitUntil(
			() =>
			{
				page.PressWithControl("k");

				return page.IsShown(WorkflowBrowser.OpenPalette);
			},
			"the shortcut to open the palette");
		page.Press(Keys.Escape);
		page.WaitUntil(() => !page.IsShown(WorkflowBrowser.OpenPalette), "the palette to close");
		page.ClickUntil(WorkflowBrowser.Button("Terminate"), () => page.IsShown(WorkflowBrowser.DialogButton("Terminate")), "the confirmation");

		page.PressWithControl("k");

		// The circuit takes what the browser sends in order, so a palette asked for above is open once this has closed the
		// confirmation.
		page.ClickUntil(WorkflowBrowser.DialogButton("Cancel"), () => !page.IsShown(WorkflowBrowser.DialogButton("Cancel")), "the confirmation to close");
		Assert.False(page.IsShown(WorkflowBrowser.OpenPalette));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void SavingRenamingAndDeletingAFilter_KeepsTheFocus()
	{
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore { QueryResult = new WorkflowQueryResult { Instances = [] } },
			new FakeWorkflowClient());
		using WorkflowBrowser page = new(host.BaseAddress);
		By name = By.CssSelector("[data-testid='wf-saved-name']");
		By rename = By.CssSelector("button[aria-label='Rename saved filter Broken']");
		By renamed = By.CssSelector("button[aria-label='Rename saved filter Mine']");

		page.Open("/hubs/default/instances?status=Failed");
		page.WaitUntil(() => page.IsEnabled(WorkflowBrowser.Button("Save filter")), "the saved filters");

		page.TabToAndPress(WorkflowBrowser.Button("Save filter"), "the button that saves the filter", Keys.Enter);
		page.WaitUntil(() => page.HasFocus(name), "the focus in the name");
		page.Press("Broken");
		page.Press(Keys.Enter);

		page.WaitUntil(() => page.HasFocus(WorkflowBrowser.Button("Save filter")), "the focus back on the button that saves");

		page.TabToAndPress(rename, "the button that renames", Keys.Enter);
		page.WaitUntil(() => page.HasFocus(name), "the focus in the name to change");
		page.Script("document.activeElement.select();");
		page.Press("Mine");
		page.Press(Keys.Enter);

		page.WaitUntil(() => page.HasFocus(renamed), "the focus on the button that renames the renamed filter");

		By delete = By.CssSelector("button[aria-label='Delete saved filter Mine']");
		page.TabToAndPress(delete, "the button that deletes", Keys.Enter);
		page.WaitUntil(() => page.IsEnabled(WorkflowBrowser.DialogButton("Cancel")), "the confirmation to say no to");
		page.TabToAndPress(WorkflowBrowser.DialogButton("Cancel"), "the button that cancels", Keys.Enter);
		page.WaitUntil(() => page.HasFocus(delete), "the focus back on the button that deletes");

		page.Press(Keys.Enter);
		page.WaitUntil(() => page.IsEnabled(WorkflowBrowser.DialogButton("Delete")), "the confirmation");
		page.TabToAndPress(WorkflowBrowser.DialogButton("Delete"), "the button that confirms", Keys.Enter);

		// The button that was pressed is gone with its filter, and there is none left, so saving is what comes next.
		page.WaitUntil(() => !page.IsShown(renamed), "the filter to be gone");
		page.WaitUntil(() => page.HasFocus(WorkflowBrowser.Button("Save filter")), "the focus on the button that saves, after the deletion");
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Terminate_IsReachedAndConfirmedWithTheKeyboardAlone()
	{
		FakeWorkflowClient client = new();
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore { Snapshot = RunFixtures.Snapshot(WorkflowStatus.Running), History = RunFixtures.History(ending: null) },
			client);
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open($"/hubs/default/instances/{RunFixtures.INSTANCE_ID}");
		// The circuit has to have taken over before keys mean anything, which the graph's script shows.
		page.WaitForInteractiveGraph();

		page.TabToAndPress(WorkflowBrowser.Button("Terminate"), "the Terminate button", Keys.Enter);

		// Activating it only opens a confirmation, and the dialog keeps the focus inside itself.
		page.WaitUntil(() => page.IsEnabled(WorkflowBrowser.DialogButton("Terminate")), "the confirmation");
		page.TabToAndPress(WorkflowBrowser.DialogButton("Terminate"), "the button that confirms", Keys.Enter);

		page.WaitForText("Termination requested.");
		Assert.Contains(client.Calls, call => call.StartsWith($"terminate:{RunFixtures.INSTANCE_ID}:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void BulkTerminate_SelectsAnInstanceAndConfirmsWithTheKeyboardAlone()
	{
		const string InstanceId = "order-44";

		WorkflowSnapshot completed = RunFixtures.Snapshot(WorkflowStatus.Completed);
		WorkflowSnapshot running = RunFixtures.Snapshot(WorkflowStatus.Running, InstanceId);
		FakeWorkflowClient client = new();
		using WorkflowHost host = WorkflowHost.Start(
			new FakeWorkflowStore
			{
				QueryResult = new WorkflowQueryResult { Instances = [completed, running] },
				// A bulk action reads each instance again, so the store has to know them.
				SnapshotsById = new Dictionary<string, WorkflowSnapshot> { [completed.Instance.InstanceId] = completed, [InstanceId] = running },
				Counts = new Dictionary<WorkflowStatus, long> { [WorkflowStatus.Completed] = 1, [WorkflowStatus.Running] = 1 },
			},
			client);
		using WorkflowBrowser page = new(host.BaseAddress);

		page.Open("/hubs/default/instances");
		page.WaitForText(InstanceId);

		// The checkbox of the row is named after the instance. Space ticks it, and the bar of bulk actions appears.
		By row = By.CssSelector($"[role='checkbox'][aria-label='Select {InstanceId}']");
		page.DoUntil(
			() =>
			{
				page.TabToAndPress(row, "the checkbox of the instance", Keys.Space);
				return true;
			},
			() => page.IsShown(By.CssSelector("[aria-label='Bulk actions']")),
			"the bar of bulk actions");
		page.WaitForText("1 selected");

		page.TabToAndPress(WorkflowBrowser.Button("Terminate selected"), "the button that terminates the selection", Keys.Enter);
		page.WaitUntil(() => page.IsEnabled(WorkflowBrowser.DialogButton("Terminate")), "the confirmation");
		page.TabToAndPress(WorkflowBrowser.DialogButton("Terminate"), "the button that confirms", Keys.Enter);

		page.WaitForText("Termination requested for 1 instance(s).");
		Assert.Contains(client.Calls, call => call.StartsWith($"terminate:{InstanceId}:", StringComparison.Ordinal));
	}

	private static bool IsSelected(WorkflowBrowser page, string name)
		=> string.Equals(page.Attribute(WorkflowBrowser.GraphNode(name), "aria-label"), $"{name}, selected", StringComparison.Ordinal);

	// Where the first node of the graph is on the page, which is what a move or a zoom of the view changes.
	private static (double Left, double Width) NodeBox(WorkflowBrowser page)
	{
		string[] box = ((string)page.Script("const box = document.querySelector('[data-testid=wf-graph-node]').getBoundingClientRect(); return `${box.left} ${box.width}`;")!).Split(' ');

		return (double.Parse(box[0], CultureInfo.InvariantCulture), double.Parse(box[1], CultureInfo.InvariantCulture));
	}

	private static bool HasClass(IWebElement element, string name)
		=> (element.GetDomAttribute("class") ?? string.Empty).Split(' ').Contains(name, StringComparer.Ordinal);
}
