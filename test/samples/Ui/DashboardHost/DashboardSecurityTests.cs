// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Dashboards;

namespace GoldBull.Ui.DashboardHost.Selenium;

/// <summary>
/// What viewers with fewer rights than the owner see on a shared dashboard: each reads the workflow API with their own
/// token. The owner is the control that shows the hidden values are there to be seen.
/// </summary>
/// <remarks>Needs a Docker engine for PostgreSQL; it skips where none answers.</remarks>
[Collection(nameof(DashboardHostCollection))]
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test classes are public.")]
public sealed class DashboardSecurityTests
{
	private const string ALL_SCOPES = "workflow.discovery.read workflow.hubs.list workflow.workflows.list workflow.workflows.read workflow.workers.read";
	private const string LIST_SCOPES = "workflow.discovery.read workflow.hubs.list workflow.workflows.list";
	private const string HOSTILE_TEXT = "<img src=x onerror=\"window.pwned=1\">";
	private const string HIDDEN_WORKFLOW = "PurchaseApprovalWorkflow";

	private static readonly string[] _widgets = ["Running now", "By status", "Over time", "Every instance", "Runs of one", "Workers", "Other hub"];

	[Fact]
	[Trait("Case", "TC-SECURITY-008")]
	public async Task ANameRestrictedViewer_SeesOnlyWhatItsOwnTokenReads()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await SkipWithoutDockerAsync(cancellationToken).ConfigureAwait(true);
		SecurityStack stack = await SecurityStack.StartAsync(cancellationToken).ConfigureAwait(true);
		await using (stack.ConfigureAwait(true))
		{
			SecurityHost host = await SecurityHost.StartAsync(stack, ALL_SCOPES, cancellationToken).ConfigureAwait(true);
			await using (host.ConfigureAwait(true))
			{
				(Guid shared, Guid unshared) = await SeedAsync(host.Store, cancellationToken).ConfigureAwait(true);

				// The owner first: what the owner's reads left behind must not reach the next viewer.
				stack.UseUser("alice", "*");
				using (DashboardBrowser owner = new(host.BaseAddress))
				{
					string seen = await OpenAsync(owner, shared).ConfigureAwait(true);

					Assert.Contains(SecurityStack.ALLOWED_INSTANCE, seen, StringComparison.Ordinal);
					Assert.Contains(SecurityStack.HIDDEN_INSTANCE, seen, StringComparison.Ordinal);
					Assert.Contains(SecurityStack.OTHER_HUB_INSTANCE, seen, StringComparison.Ordinal);
					Assert.Contains(HIDDEN_WORKFLOW, seen, StringComparison.Ordinal);
					Assert.Equal("1", Value(owner, "Running now"));
					Assert.Contains(SecurityStack.OTHER_HUB, ScopeNames(owner), StringComparison.Ordinal);
					Assert.Equal(3, Commands(owner, shared));
					AssertNothingRan(owner);
				}

				stack.UseUser("bob", "EchoWorkflow*", SecurityStack.HUB);
				using DashboardBrowser viewer = new(host.BaseAddress);
				string restricted = await OpenAsync(viewer, shared).ConfigureAwait(true);

				Assert.Contains(SecurityStack.ALLOWED_INSTANCE, restricted, StringComparison.Ordinal);
				AssertNowhere(viewer, SecurityStack.HIDDEN_INSTANCE, SecurityStack.OTHER_HUB_INSTANCE, HIDDEN_WORKFLOW);
				Assert.Equal("0", Value(viewer, "Running now"));
				Assert.Contains("permission", Text(viewer, "Other hub"), StringComparison.OrdinalIgnoreCase);
				Assert.DoesNotContain(SecurityStack.OTHER_HUB, ScopeNames(viewer), StringComparison.Ordinal);
				AssertNothingRan(viewer);
				AssertNothingStored(viewer);

				// Sharing to view gives the definition and nothing else.
				Assert.Equal(0, Commands(viewer, shared));

				// What is not shared answers as what does not exist.
				await viewer.OpenAsync($"dashboards/{unshared}").ConfigureAwait(true);
				viewer.WaitUntil(() => viewer.MainText.Contains("Not found", StringComparison.Ordinal), "the answer for another's dashboard");
				Assert.DoesNotContain("Private plans", viewer.MainText, StringComparison.Ordinal);
				await viewer.OpenAsync("dashboards").ConfigureAwait(true);
				viewer.WaitUntil(() => viewer.MainText.Contains("Operations", StringComparison.Ordinal), "the list");
				Assert.DoesNotContain("Private plans", viewer.MainText, StringComparison.Ordinal);
			}
		}
	}

	[Fact]
	[Trait("Case", "TC-SECURITY-007")]
	public async Task ALowScopeViewer_SeesForbiddenWidgetsAndNoEarlierData()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		await SkipWithoutDockerAsync(cancellationToken).ConfigureAwait(true);
		SecurityStack stack = await SecurityStack.StartAsync(cancellationToken).ConfigureAwait(true);
		await using (stack.ConfigureAwait(true))
		{
			SecurityHost host = await SecurityHost.StartAsync(stack, LIST_SCOPES, cancellationToken).ConfigureAwait(true);
			await using (host.ConfigureAwait(true))
			{
				(Guid shared, _) = await SeedAsync(host.Store, cancellationToken).ConfigureAwait(true);
				stack.UseUser("carol", "*");
				using DashboardBrowser viewer = new(host.BaseAddress);
				await OpenAsync(viewer, shared).ConfigureAwait(true);

				// Without the scopes to read one instance or the workers, those widgets say so and hold no rows.
				foreach (string widget in (string[])["Runs of one", "Workers"])
				{
					Assert.Contains("not available", Text(viewer, widget), StringComparison.OrdinalIgnoreCase);
					Assert.Equal(0L, viewer.Script("return arguments[0].querySelectorAll('tbody tr').length;", Widget(viewer, widget)));
				}

				Assert.Contains(SecurityStack.HIDDEN_INSTANCE, Text(viewer, "Every instance"), StringComparison.Ordinal);
				AssertNothingStored(viewer);
			}
		}
	}

	private static async Task SkipWithoutDockerAsync(CancellationToken cancellationToken)
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(cancellationToken).ConfigureAwait(false);
		Assert.SkipUnless(engine.IsAvailable, engine.Reason ?? "No Docker engine answers.");
	}

	private static async Task<(Guid Shared, Guid Unshared)> SeedAsync(IDashboardStore store, CancellationToken cancellationToken)
	{
		DashboardPrincipal owner = new(SecurityStack.ISSUER, "alice");
		DashboardDefinition definition = new()
		{
			SchemaVersion = DashboardDefinition.CURRENT_SCHEMA_VERSION,
			Title = "Operations",
			Description = HOSTILE_TEXT,
			Widgets =
			[
				Widget("running", DashboardWidgetKinds.STAT, "Running now", "instances.byStatus", new() { Field = "status", Operator = "in", Values = ["Running"] }),
				Widget("status", DashboardWidgetKinds.BAR, "By status", "instances.byStatus"),
				Widget("trend", DashboardWidgetKinds.TIME_SERIES, "Over time", "instances.trend"),
				Widget("list", DashboardWidgetKinds.TABLE, "Every instance", "instances.list"),
				Widget("runs", DashboardWidgetKinds.TABLE, "Runs of one", "runs.recent", new() { Field = "name", Operator = "equals", Values = [HIDDEN_WORKFLOW] }),
				Widget("workers", DashboardWidgetKinds.TABLE, "Workers", "workers"),
				Widget("other", DashboardWidgetKinds.TABLE, "Other hub", "instances.list", scope: SecurityStack.OTHER_HUB),
				new() { Id = "note", Kind = DashboardWidgetKinds.TEXT, Title = HOSTILE_TEXT, Options = new Dictionary<string, JsonElement> { ["text"] = JsonSerializer.SerializeToElement(HOSTILE_TEXT) } },
			],
		};

		Guid shared = await CreateAsync(definition).ConfigureAwait(false);
		Guid unshared = await CreateAsync(definition with { Title = "Private plans" }).ConfigureAwait(false);
		DashboardResult result = await store.SetSharesAsync(owner, shared, [new(DashboardPrincipalKind.Everyone, null, DashboardPermission.View)], cancellationToken).ConfigureAwait(false);
		Assert.Equal(DashboardStatus.Ok, result.Status);

		return (shared, unshared);

		async Task<Guid> CreateAsync(DashboardDefinition content)
		{
			DashboardResult<StoredDashboard> created = await store.CreateAsync(
				owner,
				new DashboardContent(content.Title, content.Description, DashboardDefinitionJson.Serialize(content), content.SchemaVersion),
				cancellationToken).ConfigureAwait(false);

			return created.Value!.Summary.Id;
		}
	}

	private static DashboardWidget Widget(string id, string kind, string title, string dataset, DashboardFilter? filter = null, string? scope = null)
		=> new() { Id = id, Kind = kind, Title = title, Width = 12, Data = new() { Source = "workflow", Dataset = dataset, Scope = scope, Filters = filter is null ? [] : [filter] } };

	// Opens the dashboard, waits until every widget has its answer and gives everything the page holds.
	private static async Task<string> OpenAsync(DashboardBrowser browser, Guid id)
	{
		await browser.OpenAsync($"dashboards/{id}").ConfigureAwait(true);
		browser.WaitForHeading("Operations");
		browser.WaitUntil(
			() => browser.Count(By.CssSelector(".dash-widget")) == _widgets.Length + 1
				&& !(bool)browser.Script("return [...document.querySelectorAll('.dash-widget-body')].some(b => b.innerText.includes('Loading') || b.innerText.trim() === '');")!,
			"the answers of every widget");
		browser.Script("document.querySelectorAll('details').forEach(d => d.open = true);");

		return (string)browser.Script("return document.documentElement.outerHTML;")!;
	}

	private static IWebElement Widget(DashboardBrowser browser, string title)
		=> browser.Find(By.XPath($"//section[contains(@class,'dash-widget')][h2[normalize-space(.)='{title}']]"));

	private static string Text(DashboardBrowser browser, string title) => Widget(browser, title).Text;

	private static string Value(DashboardBrowser browser, string title) => Text(browser, title).Split('\n', StringSplitOptions.TrimEntries)[^1];

	private static string ScopeNames(DashboardBrowser browser)
		=> (string)browser.Script("return [...document.querySelectorAll('[data-testid=dash-scope] option')].map(o => o.text).join(' ');")!;

	// What changes a dashboard: edit, share and delete.
	private static int Commands(DashboardBrowser browser, Guid id)
		=> browser.Count(By.CssSelector($"[data-testid=dash-edit-{id}], [data-testid=dash-share-{id}], [data-testid=dash-delete-{id}]"));

	// The page with everything opened, and what the charts were given.
	private static void AssertNowhere(DashboardBrowser browser, params string[] hidden)
	{
		string held = (string)browser.Script(
			"""
			const charts = [...document.querySelectorAll('.dash-chart [_echarts_instance_]')].map(e => JSON.stringify(window.echarts.getInstanceByDom(e).getOption()));
			return document.documentElement.outerHTML + charts.join('');
			""")!;

		Assert.All(hidden, value => Assert.DoesNotContain(value, held, StringComparison.Ordinal));
	}

	private static void AssertNothingRan(DashboardBrowser browser)
	{
		Assert.Equal(true, browser.Script("return window.pwned === undefined && !document.querySelector('main img');"));
		Assert.Contains(HOSTILE_TEXT, browser.MainText, StringComparison.Ordinal);
	}

	// Results stay in the memory of the circuit.
	private static void AssertNothingStored(DashboardBrowser browser)
	{
		string stored = (string)browser.Script("return JSON.stringify(Object.entries(localStorage)) + JSON.stringify(Object.entries(sessionStorage)) + document.cookie;")!;

		Assert.DoesNotContain("-allowed-", stored, StringComparison.Ordinal);
		Assert.DoesNotContain("-hidden-", stored, StringComparison.Ordinal);
	}
}
