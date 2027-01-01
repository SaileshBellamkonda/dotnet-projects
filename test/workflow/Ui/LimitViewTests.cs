// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the limits screen and its fairness tab: shown only with the feature and the read policy, read only without the
/// manage policy, and the empty, error and loaded states.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LimitViewTests : WorkflowUiTestContext
{
	[Theory]
	[InlineData(false, true, "Feature not available")]
	[InlineData(true, false, "Access denied")]
	public void WithoutTheFeatureOrThePermission_NothingIsRead(bool offered, bool authorized, string state)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.LIMITS] : [], authorized ? [] : [WorkflowApiPolicyNames.LIMITS_READ]);

		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();

		cut.WaitForAssertion(() => Assert.Contains(state, cut.Markup, StringComparison.Ordinal));
		Assert.Empty(LimitClient.Calls);
	}

	[Theory]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task TheNavigationEntry_NeedsTheFeatureAndThePermission(bool offered, bool authorized)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.LIMITS] : [], authorized ? [] : [WorkflowApiPolicyNames.LIMITS_READ]);
		IUiPermissionProvider permissions = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);

		bool granted = await permissions.IsGrantedAsync(WorkflowUiPermissions.LIMITS, Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true);

		Assert.Equal(offered && authorized, granted);
	}

	[Fact]
	public void ALimit_ShowsWhatRunsAndWaitsUnderEveryKey()
	{
		OfferFeatures([WorkflowApiFeatureNames.LIMITS]);
		OneLimit();

		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tbody tr")));
		string[] cells = [.. cut.FindAll("tbody tr td").Select(static cell => cell.TextContent.Trim())];
		Assert.Contains("4 per 00:01:00", cells);
		Assert.Contains("3", cells);
		Assert.Contains("5", cells);
		Assert.Contains("tenant-a", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("get:default:mail", LimitClient.Calls);
		Assert.NotEmpty(cut.FindAll("[data-testid=wf-limit-save]"));
	}

	[Fact]
	public void WithoutTheManagePolicy_NothingCanBeChanged()
	{
		OfferFeatures([WorkflowApiFeatureNames.LIMITS], WorkflowApiPolicyNames.LIMITS_MANAGE);
		OneLimit();

		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tbody tr")));
		Assert.Empty(cut.FindAll("[data-testid=wf-limit-save]"));
		Assert.Empty(cut.FindAll("[aria-label='Delete mail']"));
	}

	[Fact]
	public void NoLimit_SaysSo()
	{
		OfferFeatures([WorkflowApiFeatureNames.LIMITS]);

		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();

		cut.WaitForAssertion(() => Assert.Contains("This task hub defines no limit.", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void AFailedRead_ShowsTheError()
	{
		OfferFeatures([WorkflowApiFeatureNames.LIMITS]);
		LimitClient.ListResponse = FakeWorkflowApiClient.Failed<IReadOnlyList<WorkflowLimitDefinitionModel>>(HttpStatusCode.InternalServerError);

		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();

		cut.WaitForAssertion(() => Assert.Contains("Could not list the limits (500).", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public async Task ASavedLimit_IsSentWithWhatWasEntered()
	{
		OfferFeatures([WorkflowApiFeatureNames.LIMITS]);
		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();
		cut.WaitForElement("[data-testid=wf-limit-save]");

		await cut.Find("[data-testid=wf-limit-name]").InputAsync("mail").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-limit-concurrent]").InputAsync("2").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-limit-save]").ClickAsync(new()).ConfigureAwait(true);

		WorkflowLimitDefinitionModel saved = Assert.Single(LimitClient.SavedLimits);
		Assert.Equal("mail", saved.Name);
		Assert.Equal(2, saved.MaxConcurrent);
		Assert.Null(saved.RatePermits);
		Assert.Equal(1, saved.Burst);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheFairnessTab_ShowsTenantsAndExplainsTheWeight(bool manage)
	{
		OfferFeatures([WorkflowApiFeatureNames.LIMITS], manage ? [] : [WorkflowApiPolicyNames.LIMITS_MANAGE]);
		LimitClient.UsageResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowFairnessUsageResponse>>(
		[
			new() { Key = "tenant-a", Weight = 3, Running = 2, Waiting = 7, OldestWaitingAt = DateTime.UtcNow.AddMinutes(-5) },
		]);
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/limits?tab=fairness");

		IRenderedComponent<LimitsPage> cut = Render<LimitsPage>();

		cut.WaitForAssertion(() => Assert.Contains("tenant-a", cut.Markup, StringComparison.Ordinal));
		Assert.Contains("step starts between tenants, not running time", cut.Markup, StringComparison.Ordinal);
		Assert.Contains("running cap limits how many worker slots", cut.Markup, StringComparison.Ordinal);
		Assert.Equal(manage, cut.FindAll("[data-testid=wf-fairness-save]").Count == 1);
		Assert.Equal(manage, cut.FindAll("[data-testid=wf-fairness-key-save]").Count == 1);
	}

	[Fact]
	public void TheHubAddressOfTheScreen_IsKeptAcrossHubs()
	{
		WorkflowUiUrls urls = Services.GetRequiredService<WorkflowUiUrls>();

		Assert.Equal("workflow/hubs/h/limits", urls.ForHub("h").Limits);
	}

	private void OneLimit()
	{
		LimitClient.ListResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowLimitDefinitionModel>>(
			[new() { Name = "mail", MaxConcurrent = 10, RatePermits = 4, RatePeriod = TimeSpan.FromMinutes(1) }]);
		LimitClient.LimitUsage =
		[
			new() { Name = "mail", Key = "tenant-a", IsDefined = true, Running = 1, Waiting = 4, OldestWaitingAt = DateTime.UtcNow.AddMinutes(-2) },
			new() { Name = "mail", Key = "tenant-b", IsDefined = true, Running = 2, Waiting = 1 },
		];
	}
}
