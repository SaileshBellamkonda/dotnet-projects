// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

using AngleSharp.Dom;

using GoldBull.Ui;
using GoldBull.Workflow.Ui.History;
using GoldBull.Workflow.Ui.Live;
using GoldBull.Workflow.Ui.Services;

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Routing;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowDetailPageBreadcrumbTests
{
	private static string Of(string instanceId) => "workflow/hubs/default/instances/" + instanceId;

	private static string Selector(string way) => way == TREE ? ".wf-children a" : ".wf-step a";

	private static string TabOf(string way) => way == TREE ? "overview" : "step";

	private static WorkflowInstanceResponse Instance(string instanceId)
	{
		int level = Array.IndexOf(_chain, instanceId);

		return new()
		{
			InstanceId = instanceId,
			ExecutionId = "e-" + instanceId,
			Name = level < 0 ? "Other" : _names[level],
			Status = "Running",
			ParentInstanceId = level > 0 ? _chain[level - 1] : null,
			ParentExecutionId = level > 0 ? "e-" + _chain[level - 1] : null,
			CreatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
			LastUpdatedTime = new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero),
		};
	}

	private static string[] Crumbs(IRenderedComponent<Router> cut)
		=> [.. cut.FindAll(".wf-breadcrumb ol > li:not([aria-hidden=true])").Select(static item => item.TextContent.Trim())];

	private static string[] CrumbLinks(IRenderedComponent<Router> cut)
		=> [.. cut.FindAll(".wf-breadcrumb a").Select(static link => link.GetAttribute("href")!)];

	private static string ParentLink(IRenderedComponent<Router> cut) => cut.Find("[data-testid=wf-detail-parent] a").GetAttribute("href")!;

	private static IElement Button(IRenderedComponent<Router> cut, string text)
		=> cut.FindAll("[data-testid=wf-detail-actions] button").Single(button => button.TextContent.Trim() == text);

	// A page that is not shown whole, on which the breadcrumb must not bring a heading of its own.
	private static void NoHeadingFromTheTrail(IRenderedComponent<Router> cut)
	{
		Assert.InRange(cut.FindAll("h1").Count, 0, 1);
		Assert.Empty(cut.FindAll(".wf-breadcrumb h1, .wf-breadcrumb h2, .wf-breadcrumb h3, .wf-breadcrumb [role=heading]"));
	}

	// The crumbs of a page that has been read, which has one heading.
	private static void Expect(IRenderedComponent<Router> cut, params string[] crumbs)
		=> cut.WaitForAssertion(() =>
		{
			Assert.Equal(crumbs, Crumbs(cut));
			Assert.Single(cut.FindAll("h1"));
		});

	// What the API answers from now on: the instance, and a run of it that started one child, the next of the chain unless
	// another one is named.
	private void Serve(string instanceId, string? starts = null)
	{
		int level = Array.IndexOf(_chain, instanceId);
		string? child = starts ?? (level >= 0 && level + 1 < _chain.Length ? _chain[level + 1] : null);
		int childLevel = child is null ? -1 : Array.IndexOf(_chain, child);
		JsonObject[] records = child is null
			? [RunGraphFixtures.Turn(), RunGraphFixtures.Started("{}")]
			: [RunGraphFixtures.Turn(), RunGraphFixtures.Started("{}"), RunGraphFixtures.SubWorkflowCreated(0, childLevel < 0 ? "Other" : _names[childLevel], child)];
		IReadOnlyList<WorkflowHistoryEventResponse> history = RunGraphFixtures.History(records);

		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(Instance(instanceId));
		ApiClient.GetWorkflowHistoryPageResponse = FakeWorkflowApiClient.Ok(RunGraphSummaryRows.Of(history));

		foreach (WorkflowHistoryEventResponse row in history)
		{
			ApiClient.HistoryEvents[row.SequenceNumber] = row;
		}
	}

	private IRenderedComponent<Router> StartAt(string instanceId)
	{
		Serve(instanceId);
		IRenderedComponent<Router> cut = this.RenderRoute(Of(instanceId));
		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("h1")));

		return cut;
	}

	// A navigation to an address, with the API answering for the instance the address names.
	private Task GoAsync(IRenderedComponent<Router> cut, string address)
		=> cut.InvokeAsync(() =>
		{
			Serve(address.Split('?')[0].Split('/')[^1]);
			Navigation.NavigateTo(address);
		});

	private Task TabAsync(IRenderedComponent<Router> cut, string tab)
		=> cut.InvokeAsync(() => Navigation.NavigateTo(tab == "step"
			? Navigation.GetUriWithQueryParameter("step", CHILD_STEP)
			: Navigation.GetUriWithQueryParameter("tab", tab)));

	// Clicks the link of the page that leads to an instance, on the tab that has it.
	private async Task ClickAsync(IRenderedComponent<Router> cut, string selector, string instanceId, string? tab = null, MouseEventArgs? click = null)
	{
		if (tab is not null)
		{
			await TabAsync(cut, tab).ConfigureAwait(true);
		}

		cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(selector), link => link.GetAttribute("href") == Of(instanceId)));
		await cut.FindAll(selector).First(link => link.GetAttribute("href") == Of(instanceId)).ClickAsync(click ?? new MouseEventArgs()).ConfigureAwait(true);
	}

	private async Task FollowAsync(IRenderedComponent<Router> cut, string selector, string instanceId)
	{
		await ClickAsync(cut, selector, instanceId).ConfigureAwait(true);
		await GoAsync(cut, Of(instanceId)).ConfigureAwait(true);
	}

	private async Task OpenChildAsync(IRenderedComponent<Router> cut, string way, string instanceId, string? status = null, bool ofItsOwn = false)
	{
		await ClickAsync(cut, Selector(way), instanceId, TabOf(way)).ConfigureAwait(true);
		await cut.InvokeAsync(() =>
		{
			Serve(instanceId);
			WorkflowInstanceResponse child = Instance(instanceId) with { Status = status ?? "Running" };
			ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(ofItsOwn ? child with { ParentInstanceId = null, ParentExecutionId = null } : child);
			Navigation.NavigateTo(Of(instanceId));
		}).ConfigureAwait(true);
		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("h1")));
	}

	// From the root to the grandchild by the tree of each page.
	private async Task<IRenderedComponent<Router>> WalkToGrandchildAsync()
	{
		IRenderedComponent<Router> cut = StartAt(ROOT);
		await OpenChildAsync(cut, TREE, CHILD).ConfigureAwait(true);
		await OpenChildAsync(cut, TREE, GRANDCHILD).ConfigureAwait(true);
		Expect(cut, "Workflows", "Order", "Shipment", "Label");

		return cut;
	}

	private string[] Reads() => [.. ApiClient.Calls.Where(static call => call.StartsWith("get:", StringComparison.Ordinal))];
}
