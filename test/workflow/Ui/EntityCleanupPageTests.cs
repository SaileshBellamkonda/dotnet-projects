// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Renders <see cref="EntityCleanupPage"/> against a <see cref="FakeWorkflowApiClient"/>: the scan-disabled guard,
/// a successful scan's results, the no-candidates case, an API error, apply of the ticked entities, and the discarding of a
/// stale scan.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class EntityCleanupPageTests : WorkflowUiTestContext
{
	public EntityCleanupPageTests() => Offer(reviewedApply: true);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void TheBackLink_LeadsToTheEntitiesOfTheHub()
	{
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();

		Assert.Equal("workflow/hubs/default/entities", cut.FindAll("a").Single(static link => link.TextContent.Contains("Entities", StringComparison.Ordinal)).GetAttribute("href"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithNeitherOptionChecked_ClickingScanCallsNothing()
	{
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();

		Assert.True(ScanButton(cut).HasAttribute("disabled"));
		ScanButton(cut).Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("cleanup:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithOrphanedLocksAndEmptyCandidates_RendersBothSections()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = ["@counter@a"],
			EmptyEntityInstanceIds = ["@counter@b"],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		Assert.Contains("@counter@a", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("@counter@b", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("cleanup:default", ApiClient.Calls);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithNoCandidatesFound_RendersTheNoCandidatesMessage()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = [],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		Assert.Contains("No cleanup candidates found.", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenTheApiRejectsTheScan_RendersTheErrorAlert()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.NotFound<EntityCleanupResponse>();

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		Assert.Contains("Could not run the cleanup scan (404).", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenNotAuthorizedToClean_ShowsAWarningAndRendersNoForm()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal),
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(
				policy => policy,
				policy => !string.Equals(policy, WorkflowApiPolicyNames.ENTITIES_CLEAN, StringComparison.Ordinal),
				StringComparer.Ordinal),
		});

		// The view alone: the page refuses a user who lacks the right before the view exists, so the warning inside the view is
		// what a right that is taken away after the page was built meets.
		IRenderedComponent<EntityCleanupView> cut = Render<EntityCleanupView>();

		Assert.Contains("You are not authorized to manage entity cleanup.", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("button"));
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("cleanup:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithNoEmptyCandidates_ApplyButtonIsAbsent()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = ["@counter@a"],
			EmptyEntityInstanceIds = [],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		Assert.Null(ApplyButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithEmptyCandidates_ApplyButtonAppears()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b"],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		Assert.NotNull(ApplyButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ApplyButton_CancelingTheConfirmDialog_CallsNothing()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b"],
		});

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		ApplyButton(cut)!.Click();
		DialogButton(dialogHost, "Cancel").Click();

		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("cleanup-apply:", StringComparison.Ordinal));
		Assert.Null(ApiClient.LastApplyEntityCleanupRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ApplyButton_ConfirmingTheDialog_CallsApplyAndRendersTheResult()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b", "@counter@c"],
		});
		ApiClient.ApplyEntityCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupApplyResponse { DeletedInstanceIds = ["@counter@b"] });

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		ApplyButton(cut)!.Click();
		DialogButton(dialogHost, "Delete").Click();

		Assert.Contains("cleanup-apply:default", ApiClient.Calls);
		Assert.Contains("Deleted 1 of 2 reviewed entities.", cut.Markup, StringComparison.Ordinal);

		// Fewer entities were actually deleted than were reviewed in the scan - the message this page owes the
		// operator so a smaller number never silently reads as "the rest failed" instead of "no longer qualified".
		Assert.Contains("Fewer entities were deleted than reviewed", cut.Markup, StringComparison.Ordinal);

		// Found by manual browser verification: without this, the button stayed enabled after a successful apply,
		// and clicking it again reopened the confirm dialog quoting the now-stale reviewed count.
		Assert.Null(ApplyButton(cut));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Apply_SendsOnlyTheIdsShownAndTicked()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = ["@counter@locked"],
			EmptyEntityInstanceIds = ["@counter@b", "@counter@c", "@counter@d"],
		});

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();
		TickOf(cut, "@counter@c").Click();
		ApplyButton(cut)!.Click();
		Assert.Contains("This will permanently delete 2 entities.", dialogHost.Markup, StringComparison.Ordinal);
		DialogButton(dialogHost, "Delete").Click();

		Assert.Equal(["@counter@b", "@counter@d"], ApiClient.LastApplyEntityCleanupRequest!.InstanceIds);
		Assert.Equal(2, ApiClient.LastApplyEntityCleanupRequest.Limit);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithNothingTicked_ApplyIsDisabled_AndTickingAllEnablesIt()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b"],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();
		TickOf(cut, "All empty entities").Click();

		Assert.True(ApplyButton(cut)!.HasAttribute("disabled"));

		TickOf(cut, "All empty entities").Click();

		Assert.False(ApplyButton(cut)!.HasAttribute("disabled"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WithNothingTicked_ApplyingAnyway_OpensNoDialog_AndSendsNoRequest()
	{
		// The API refuses an apply that names no entity, so the page never builds one: with no reviewed list there is
		// nothing to confirm and nothing to send, whichever way the button is reached.
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b", "@counter@c"],
		});

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();
		TickOf(cut, "@counter@b").Click();
		TickOf(cut, "@counter@c").Click();

		ApplyButton(cut)!.Click();

		Assert.True(ApplyButton(cut)!.HasAttribute("disabled"));
		Assert.Empty(dialogHost.FindAll("button"));
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("cleanup-apply:", StringComparison.Ordinal));
		Assert.Null(ApiClient.LastApplyEntityCleanupRequest);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnApiThatCannotDeleteByIds_IsNotOfferedApply()
	{
		Offer(reviewedApply: false);
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b"],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckFirstCheckbox(cut);
		ScanButton(cut).Click();

		Assert.Contains("@counter@b", cut.Markup, StringComparison.Ordinal);
		Assert.Null(ApplyButton(cut));
		Assert.Contains("cannot delete only the reviewed entities", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void Apply_SendsTheScannedIdleWindowCappedAtTheReviewedCount()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b", "@counter@c"],
		});

		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckSecondCheckbox(cut);
		IdleWindowField(cut).Change("60");
		ScanButton(cut).Click();
		ApplyButton(cut)!.Click();
		DialogButton(dialogHost, "Delete").Click();

		EntityCleanupApplyRequest? request = ApiClient.LastApplyEntityCleanupRequest;
		Assert.NotNull(request);
		Assert.Equal(TimeSpan.FromMinutes(60), request.EmptyEntityIdleWindow);
		Assert.Equal(2, request.Limit);
		Assert.Equal(["@counter@b", "@counter@c"], request.InstanceIds);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void ChangingAnInputAfterTheScan_DiscardsIt()
	{
		ApiClient.ListEntitiesForCleanupResponse = FakeWorkflowApiClient.Ok(new EntityCleanupResponse
		{
			InstanceIdsWithOrphanedLocks = [],
			EmptyEntityInstanceIds = ["@counter@b"],
		});

		IRenderedComponent<EntityCleanupPage> cut = Render<EntityCleanupPage>();
		CheckSecondCheckbox(cut);
		IdleWindowField(cut).Change("60");
		ScanButton(cut).Click();
		Assert.NotNull(ApplyButton(cut));

		// Narrowing the idle window after reviewing the results would match entities the operator never saw.
		IdleWindowField(cut).Change("1");

		Assert.Null(ApplyButton(cut));
		Assert.DoesNotContain("@counter@b", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("the scan was discarded", cut.Markup, StringComparison.Ordinal);
	}

	private void Offer(bool reviewedApply)
		=> ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal) { [WorkflowApiFeatureNames.ENTITY_CLEANUP_BY_ID] = reviewedApply },
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
		});

	/// <summary>Finds the checkbox whose label reads <paramref name="label"/>.</summary>
	private static IElement TickOf(IRenderedComponent<EntityCleanupPage> cut, string label)
		=> cut.FindAll("[role=checkbox]").Single(box => string.Equals(cut.Find($"label[for='{box.Id}']").TextContent.Trim(), label, StringComparison.Ordinal));

	/// <summary>Finds the "Scan" button by its text, not by element order: other controls have buttons of their own.</summary>
	private static IElement ScanButton(IRenderedComponent<EntityCleanupPage> cut)
		=> cut.FindAll("button").Single(button => button.TextContent.Contains("Scan", StringComparison.Ordinal));

	private static IElement? ApplyButton(IRenderedComponent<EntityCleanupPage> cut)
		=> cut.FindAll("button").SingleOrDefault(button => button.TextContent.Contains("Apply cleanup", StringComparison.Ordinal));

	/// <summary>Finds a button inside the rendered <see cref="ConfirmDialog"/> by its text.</summary>
	/// <param name="dialogHost">The separately-rendered <see cref="OverlayProvider"/> the dialog mounts into.</param>
	/// <param name="text">The button's visible text - "Cancel" or the confirm button's <c>ConfirmText</c>.</param>
	private static IElement DialogButton(IRenderedComponent<OverlayProvider> dialogHost, string text)
		=> dialogHost.FindAll("button").Single(button => button.TextContent.Contains(text, StringComparison.Ordinal));

	private static void CheckFirstCheckbox(IRenderedComponent<EntityCleanupPage> cut)
		=> cut.FindAll("[role=checkbox]")[0].Click();

	/// <summary>Checks "Report entities with no state and no pending work", which also enables the idle window field.</summary>
	private static void CheckSecondCheckbox(IRenderedComponent<EntityCleanupPage> cut)
		=> cut.FindAll("[role=checkbox]")[1].Click();

	private static IElement IdleWindowField(IRenderedComponent<EntityCleanupPage> cut)
		=> cut.Find("[data-testid=wf-cleanup-idle] input");
}
