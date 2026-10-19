// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Lumeo;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the administration screens: reached only with the admin routes, what they need and the admin permission, each
/// destructive action confirmed by typing a name, and a new key shown once.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AdminPageTests : WorkflowUiTestContext
{
	private const string RAW_KEY = "gbk_raw-secret-value";

	private static readonly string[] _allFeatures =
	[
		WorkflowApiFeatureNames.ADMIN,
		WorkflowApiFeatureNames.ADMIN_API_KEYS,
		WorkflowApiFeatureNames.ADMIN_MAINTENANCE,
		WorkflowApiFeatureNames.HUB_LIST,
	];

	[Fact]
	public void WithoutTheAdminRoutes_NoAdministrationScreenReadsOrActs()
	{
		OfferFeatures([]);

		IRenderedComponent<AdminHubsPage> hubs = Render<AdminHubsPage>();
		IRenderedComponent<AdminKeysPage> keys = Render<AdminKeysPage>();
		IRenderedComponent<AdminMaintenancePage> maintenance = Render<AdminMaintenancePage>();

		foreach (string markup in (string[])[hubs.Markup, keys.Markup, maintenance.Markup])
		{
			Assert.Contains("does not map its administration routes", markup, StringComparison.Ordinal);
		}

		Assert.Empty(AdminClient.Calls);
		Assert.Empty(maintenance.FindAll("button"));
	}

	[Fact]
	public void WithoutThePermission_TheAdministrationPagesAreRefused_AndNothingIsReadOrDone()
	{
		OfferFeatures(_allFeatures, WorkflowApiPolicyNames.ADMIN);

		IRenderedComponent<AdminHubsPage> hubs = Render<AdminHubsPage>();
		IRenderedComponent<AdminKeysPage> keys = Render<AdminKeysPage>();
		IRenderedComponent<AdminMaintenancePage> maintenance = Render<AdminMaintenancePage>();

		foreach (string markup in (string[])[hubs.Markup, keys.Markup, maintenance.Markup])
		{
			Assert.Contains("You do not have permission to open this page.", markup, StringComparison.Ordinal);
		}

		Assert.Empty(AdminClient.Calls);
	}

	[Fact]
	public void TheScreensAlone_StillSayWhatTheyNeed_WhenThePermissionIsTakenAwayAfterThePageWasBuilt()
	{
		OfferFeatures(_allFeatures, WorkflowApiPolicyNames.ADMIN);

		IRenderedComponent<AdminHubsView> hubs = Render<AdminHubsView>();
		IRenderedComponent<AdminKeysView> keys = Render<AdminKeysView>();
		IRenderedComponent<AdminMaintenanceView> maintenance = Render<AdminMaintenanceView>();

		foreach (string markup in (string[])[hubs.Markup, keys.Markup, maintenance.Markup])
		{
			Assert.Contains("workflow.admin", markup, StringComparison.Ordinal);
		}

		Assert.Empty(AdminClient.Calls);
		Assert.Empty(maintenance.FindAll("button"));
	}

	[Fact]
	public async Task TheNavigation_ShowsEachAdminEntryOnlyWithWhatItNeeds()
	{
		OfferFeatures([WorkflowApiFeatureNames.ADMIN]);
		IUiPermissionProvider permissions = Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);
		CancellationToken cancellation = Xunit.TestContext.Current.CancellationToken;

		Assert.True(await permissions.IsGrantedAsync(WorkflowUiPermissions.ADMIN_HUBS, cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowUiPermissions.ADMIN_KEYS, cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowUiPermissions.ADMIN_MAINTENANCE, cancellation).ConfigureAwait(true));
	}

	[Fact]
	public void ADeploymentWithoutAKeyStore_IsExplained()
	{
		OfferFeatures([WorkflowApiFeatureNames.ADMIN]);

		IRenderedComponent<AdminKeysPage> cut = Render<AdminKeysPage>();

		Assert.Contains("no dynamic API-key store", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(AdminClient.Calls);
	}

	[Fact]
	public void AKeyStoreThatAnswers501_IsExplainedTheSameWay()
	{
		OfferFeatures(_allFeatures);
		AdminClient.ListApiKeysResponse = FakeWorkflowApiClient.Status<IReadOnlyList<WorkflowApiKeyResponse>>(HttpStatusCode.NotImplemented);

		IRenderedComponent<AdminKeysPage> cut = Render<AdminKeysPage>();

		cut.WaitForAssertion(() => Assert.Contains("no dynamic API-key store", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void ANewKey_IsShownOnceAndForgottenWhenConfirmed()
	{
		OfferFeatures(_allFeatures);
		AdminClient.CreateApiKeyResponse = FakeWorkflowApiClient.Ok(new WorkflowApiKeyCreatedResponse
		{
			Id = Guid.NewGuid(),
			HubName = "default",
			Name = "worker",
			RawKey = RAW_KEY,
			KeyPrefix = "gbk_raw",
			Scopes = "workflow.store",
			CreatedAt = DateTimeOffset.UtcNow,
		});
		IRenderedComponent<AdminKeysPage> cut = Render<AdminKeysPage>();

		cut.Find("[data-testid=wf-key-name]").Input("worker");
		Button(cut, "Create key").Click();

		cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ui-secret")));
		Assert.Equal("workflow.store", AdminClient.LastCreateApiKeyRequest!.Scopes);
		// Masked until asked for, so it is not in the page.
		Assert.DoesNotContain(RAW_KEY, cut.Markup, StringComparison.Ordinal);
		cut.Find("button[aria-label='Show secret']").Click();
		Assert.Contains(RAW_KEY, cut.Markup, StringComparison.Ordinal);

		// Another key would take the place of this one before it is saved, so none is made while it is shown.
		Assert.True(Button(cut, "Create key").HasAttribute("disabled"));
		Button(cut, "Create key").Click();
		Assert.Single(AdminClient.Calls, static call => call.StartsWith("create-key:", StringComparison.Ordinal));

		Button(cut, "I have saved it").Click();

		cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ui-secret")));
		Assert.DoesNotContain(RAW_KEY, cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void RevokingAKey_TakesTypingItsName()
	{
		OfferFeatures(_allFeatures);
		Guid id = Guid.NewGuid();
		AdminClient.ListApiKeysResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowApiKeyResponse>>(
		[
			new WorkflowApiKeyResponse
			{
				Id = id,
				HubName = "default",
				Name = "old-worker",
				KeyPrefix = "gbk_old",
				Scopes = "workflow.store",
				IsActive = true,
				CreatedAt = DateTimeOffset.UtcNow,
				UpdatedAt = DateTimeOffset.UtcNow,
			},
		]);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminKeysPage> cut = Render<AdminKeysPage>();

		cut.Find("button[aria-label='Revoke old-worker']").Click();
		IElement confirm = dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Revoke key");
		Assert.True(confirm.HasAttribute("disabled"));

		dialogHost.Find("input").Input("old-worker");
		dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Revoke key").Click();

		cut.WaitForAssertion(() => Assert.Contains($"revoke-key:default:{id}", AdminClient.Calls));
	}

	[Fact]
	public void DeletingAHub_TakesTypingItsName()
	{
		OfferFeatures(_allFeatures);
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [new HubResponse { Name = "default" }, new HubResponse { Name = "billing" }] });
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminHubsPage> cut = Render<AdminHubsPage>();

		cut.Find("button[aria-label='Delete billing']").Click();
		Assert.True(dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Delete hub").HasAttribute("disabled"));
		Assert.Empty(AdminClient.Calls);

		dialogHost.Find("input").Input("billing");
		dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Delete hub").Click();

		cut.WaitForAssertion(() => Assert.Equal(["delete-hub:billing"], AdminClient.Calls));
	}

	[Fact]
	public void InitializingAHub_AsksFirst()
	{
		OfferFeatures([WorkflowApiFeatureNames.ADMIN]);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminHubsPage> cut = Render<AdminHubsPage>();

		// Without the hub list the selected hub is the one administered.
		cut.Find("button[aria-label='Initialize default']").Click();
		Assert.Empty(AdminClient.Calls);
		dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Initialize").Click();

		cut.WaitForAssertion(() => Assert.Contains("Task hub 'default' is initialized.", cut.Markup, StringComparison.Ordinal));
		Assert.Equal(["create-hub:default"], AdminClient.Calls);
	}

	[Theory]
	[InlineData(HttpStatusCode.Conflict, "Another round is already running")]
	[InlineData(HttpStatusCode.NotImplemented, "has no maintenance to run")]
	public void Maintenance_TakesTypingTheHubsNameAndSaysHowItWent(HttpStatusCode status, string expected)
	{
		OfferFeatures(_allFeatures);
		AdminClient.CommandResponse = FakeWorkflowApiClient.Status<string>(status);
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IRenderedComponent<AdminMaintenancePage> cut = Render<AdminMaintenancePage>();

		Button(cut, "Run maintenance").Click();
		Assert.True(dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Run now").HasAttribute("disabled"));
		dialogHost.Find("input").Input("default");
		dialogHost.FindAll("button").Single(static button => button.TextContent.Trim() == "Run now").Click();

		cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup, StringComparison.Ordinal));
		Assert.Equal(["maintenance:default"], AdminClient.Calls);
	}

	private static IElement Button<TComponent>(IRenderedComponent<TComponent> cut, string text)
		where TComponent : Microsoft.AspNetCore.Components.IComponent
		=> cut.FindAll("button").Single(button => button.TextContent.Trim() == text);
}
