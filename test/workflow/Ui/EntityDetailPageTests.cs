// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Renders <see cref="EntityDetailPage"/> against a <see cref="FakeWorkflowApiClient"/>, including the
/// catch-all route parameter carrying a key that itself contains a slash.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntityDetailPageTests : WorkflowUiTestContext
{
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AKnownEntity_RendersItsNameKeyAndState()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(SampleEntity("@counter@a", "counter", "a", state: "{\"value\":1}"));

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Contains("counter", cut.Markup, StringComparison.Ordinal);
		IElement state = cut.Find("[data-testid=wf-entity-state] .ui-json-tree");
		Assert.Contains("value", state.TextContent, StringComparison.Ordinal);
		Assert.Contains("1", state.TextContent, StringComparison.Ordinal);
		Assert.Contains("entity:default:counter:a", ApiClient.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheBackLink_LeadsToTheEntitiesOfTheHub()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "other" }] });
		Services.GetRequiredService<WorkflowHubSelection>().Select("other");
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(SampleEntity("@counter@a", "counter", "a", state: null));

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Equal("workflow/hubs/other/entities", cut.FindAll("a").Single(static link => link.TextContent.Contains("Entities", StringComparison.Ordinal)).GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ALock_IsShownWithAnIconAndWords()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1" });

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		IElement lockState = cut.Find(".wf-lock");
		Assert.Equal("Locked by @caller@1", lockState.TextContent.Trim());
		Assert.NotNull(lockState.QuerySelector("svg"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnknownEntity_RendersTheErrorAlert()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.NotFound<EntityResponse>();

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "missing"));

		Assert.Contains("Could not load entity (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityWithNoState_RendersNoStateRecorded()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(SampleEntity("@counter@a", "counter", "a", state: null));

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Contains("No state recorded.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AKeyContainingASlash_ReachesTheApiCallWhole()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(SampleEntity("@counter@a/b", "counter", "a/b", state: null));

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a/b"));

		Assert.Contains("entity:default:counter:a/b", ApiClient.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ALockedEntity_RendersTheLockCardWithHolderAndBacklog()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1", BacklogQueueSize = 2 });

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Contains("@caller@1", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("Pending operations", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnlockedEntityWithNoBacklog_RendersNoLockCard()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(SampleEntity("@counter@a", "counter", "a", state: null));

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.DoesNotContain("Pending operations", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ALockedEntity_AuthorizedToControl_ShowsForceReleaseButton()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1" });

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.NotNull(ForceReleaseButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ALockedEntity_NotAuthorizedToControl_HidesForceReleaseButton()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1" });
		DenyPolicy(WorkflowApiPolicyNames.ENTITIES_CONTROL);

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Null(ForceReleaseButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnUnlockedEntityWithBacklog_HidesForceReleaseButton()
	{
		// The Lock card itself still renders (backlog alone triggers it) but there is nothing to force-release.
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { BacklogQueueSize = 2 });

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Null(ForceReleaseButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ForceReleaseButton_CancelingTheConfirmDialog_CallsNothing()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1" });

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		ForceReleaseButton(cut)!.Click();
		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("forceReleaseLock:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ForceReleaseButton_ConfirmingTheDialog_CallsTheClientAndRendersSuccess()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1" });

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		ForceReleaseButton(cut)!.Click();
		DialogButton(dialogHost, "Force release").Click();

		Assert.Contains("forceReleaseLock:default:counter:a", ApiClient.Calls);
		Assert.Contains("force-release", cut.Markup, StringComparison.OrdinalIgnoreCase);
		Assert.Equal(2, ApiClient.Calls.Count(static call => call == "entity:default:counter:a"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ForceReleaseButton_WhenTheApiRejectsIt_RendersTheErrorAlert()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1" });
		ApiClient.ControlResponse = FakeWorkflowApiClient.NotFound<string>();

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		ForceReleaseButton(cut)!.Click();
		DialogButton(dialogHost, "Force release").Click();

		Assert.Contains("Could not force-release the lock (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityWithBacklog_ShowsViewPendingOperationsButton()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { BacklogQueueSize = 1 });

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.NotNull(ViewPendingOperationsButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnEntityWithNoBacklog_HidesViewPendingOperationsButton()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(SampleEntity("@counter@a", "counter", "a", state: null));

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		Assert.Null(ViewPendingOperationsButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ViewPendingOperationsButton_Clicked_LoadsAndRendersTheQueuedOperations()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1", BacklogQueueSize = 1 });
		ApiClient.GetEntityBacklogResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<EntityBacklogMessageResponse>>(
			[
				new EntityBacklogMessageResponse
				{
					MessageId = "m1",
					EventType = "EntityCallScheduled",
					AvailableAt = DateTimeOffset.UtcNow,
					CreatedAt = DateTimeOffset.UtcNow,
					Raw = JsonDocument.Parse("""{"eventType":"EntityCallScheduled","name":"add","replyToInstanceId":"@caller@1"}""").RootElement,
				},
			]);

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		ViewPendingOperationsButton(cut)!.Click();

		Assert.Contains("entity-backlog:default:counter:a", ApiClient.Calls);
		Assert.Contains("add", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("@caller@1", cut.Markup, StringComparison.Ordinal);

		// The kit's record table stacks into cards on a phone: each cell is labelled with the title of its column.
		IElement table = cut.Find("[data-testid=record-table]");
		Assert.Equal("Pending operations", table.GetAttribute("aria-label"));
		Assert.Equal(
			["Operation", "Enqueued at", "Sender"],
			cut.FindAll("[data-testid=record-row] td").Select(static cell => cell.GetAttribute("data-label")));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ViewPendingOperationsButton_AMessageWithNoParseableName_StillRendersARow()
	{
		// Defensive, matching the API's own non-throwing fallback: an unusual payload gets a row, not a crash.
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1", BacklogQueueSize = 1 });
		ApiClient.GetEntityBacklogResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<EntityBacklogMessageResponse>>(
			[
				new EntityBacklogMessageResponse
				{
					MessageId = "m1",
					EventType = null,
					AvailableAt = DateTimeOffset.UtcNow,
					CreatedAt = DateTimeOffset.UtcNow,
					Raw = null,
				},
			]);

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		ViewPendingOperationsButton(cut)!.Click();

		Assert.Contains("(unknown)", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ViewPendingOperationsButton_WhenTheApiRejectsIt_RendersTheErrorAlert()
	{
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(
			SampleEntity("@counter@a", "counter", "a", state: null) with { LockedBy = "@caller@1", BacklogQueueSize = 1 });
		ApiClient.GetEntityBacklogResponse = FakeWorkflowApiClient.NotFound<IReadOnlyList<EntityBacklogMessageResponse>>();

		IRenderedComponent<EntityDetailPage> cut = Render<EntityDetailPage>(parameters => parameters
			.Add(p => p.EntityName, "counter")
			.Add(p => p.EntityKey, "a"));

		ViewPendingOperationsButton(cut)!.Click();

		Assert.Contains("Could not load pending operations (404).", cut.Markup, StringComparison.Ordinal);
	}

	/// <summary>Finds the "View pending operations" button by its text, or <see langword="null"/> if it is not rendered.</summary>
	private static IElement? ViewPendingOperationsButton(IRenderedComponent<EntityDetailPage> cut)
		=> cut.FindAll("button").SingleOrDefault(button => button.TextContent.Contains("View pending operations", StringComparison.Ordinal));

	/// <summary>Finds the "Force release lock" button by its text, or <see langword="null"/> if it is not rendered.</summary>
	private static IElement? ForceReleaseButton(IRenderedComponent<EntityDetailPage> cut)
		=> cut.FindAll("button").SingleOrDefault(button => button.TextContent.Contains("Force release lock", StringComparison.Ordinal));

	/// <summary>Finds a button inside the rendered <see cref="ConfirmDialog"/> by its text.</summary>
	private static IElement DialogButton(IRenderedComponent<OverlayProvider> dialogHost, string text)
		=> dialogHost.FindAll("button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));

	/// <summary>Reconfigures <see cref="FakeWorkflowApiClient.GetEntrypointResponse"/> to deny exactly one policy.</summary>
	private void DenyPolicy(string policy) => ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
	{
		TaskHub = "default",
		Features = new Dictionary<string, bool>(StringComparer.Ordinal),
		Authorized = WorkflowApiPolicyNames.All.ToDictionary(
			candidate => candidate,
			candidate => !string.Equals(candidate, policy, StringComparison.Ordinal),
			StringComparer.Ordinal),
	});

	private static EntityResponse SampleEntity(string instanceId, string? name, string? key, string? state) => new()
	{
		InstanceId = instanceId,
		Name = name,
		Key = key,
		LastModifiedTime = DateTimeOffset.UtcNow,
		State = state,
	};
}
