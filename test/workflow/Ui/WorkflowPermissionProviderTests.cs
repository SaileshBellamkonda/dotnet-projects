// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Bunit.TestDoubles;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the permissions of the workflow module through the contract a shell uses: what the discovery document grants,
/// what a navigation entry needs, and when the document is read again.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPermissionProviderTests : WorkflowUiTestContext
{
	private static CancellationToken Cancellation => Xunit.TestContext.Current.CancellationToken;

	private IUiPermissionProvider Permissions
		=> Services.GetServices<IUiPermissionProvider>().Single(static provider => provider.ModuleId == WorkflowUiModule.ID);

	[Fact]
	public async Task PolicyAndFeatureNames_ReflectTheDiscoveryDocument()
	{
		ApiClient.GetEntrypointResponse = Entrypoint([WorkflowApiPolicyNames.WORKFLOWS_CONTROL], [WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME]);
		IUiPermissionProvider permissions = Permissions;

		Assert.True(await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_PURGE, Cancellation).ConfigureAwait(true));
		Assert.True(await permissions.IsGrantedAsync(WorkflowApiFeatureNames.WORKFLOW_SUSPEND_RESUME, Cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowApiFeatureNames.ENTITY_QUERY, Cancellation).ConfigureAwait(true));
		Assert.Single(ApiClient.Calls, static call => call.StartsWith("entrypoint:", StringComparison.Ordinal));
	}

	[Theory]
	[InlineData(true, true, new[] { "Dashboard", "Instances", "Entities" })]
	[InlineData(true, false, new[] { "Dashboard" })]
	[InlineData(false, true, new[] { "Dashboard" })]
	public async Task NavigationEntries_NeedThePermissionAndTheFeature(bool authorized, bool offered, string[] shown)
	{
		ApiClient.GetEntrypointResponse = Entrypoint(
			authorized ? [WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiPolicyNames.ENTITIES_READ] : [],
			offered ? [WorkflowApiFeatureNames.WORKFLOW_QUERY, WorkflowApiFeatureNames.ENTITY_QUERY] : []);
		IUiPermissionProvider permissions = Permissions;
		List<string> titles = [];

		foreach (UiNavItem item in Services.GetServices<UiModule>().Single().NavItems)
		{
			if (await permissions.IsGrantedAsync(item.RequiredPermission!, Cancellation).ConfigureAwait(true))
			{
				titles.Add(item.Title);
			}
		}

		Assert.Equal(shown, titles);
	}

	[Fact]
	public void MarkupGuardedByAScreenPermission_IsLeftOutWithoutTheFeature()
	{
		ApiClient.GetEntrypointResponse = Entrypoint([WorkflowApiPolicyNames.WORKFLOWS_LIST], []);

		IRenderedComponent<PermissionView> view = Render<PermissionView>(parameters => parameters
			.Add(guard => guard.ModuleId, WorkflowUiModule.ID)
			.Add(guard => guard.Permission, WorkflowUiPermissions.INSTANCES)
			.Add(guard => guard.ChildContent, (RenderFragment)(static builder => builder.AddContent(0, "shown")))
			.Add(guard => guard.Denied, (RenderFragment)(static builder => builder.AddContent(0, "hidden"))));

		view.WaitForAssertion(() => Assert.Contains("hidden", view.Markup, StringComparison.Ordinal));
		Assert.DoesNotContain("shown", view.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AFailedRead_IsReportedAndNotKept()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.InternalServerError);
		IUiPermissionProvider permissions = Permissions;

		HttpRequestException error = await Assert.ThrowsAsync<HttpRequestException>(
			() => permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).AsTask()).ConfigureAwait(true);
		ApiClient.GetEntrypointResponse = Entrypoint([WorkflowApiPolicyNames.WORKFLOWS_CONTROL], []);

		Assert.Equal(HttpStatusCode.InternalServerError, error.StatusCode);
		Assert.True(await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).ConfigureAwait(true));
	}

	[Theory]
	[InlineData(HttpStatusCode.Forbidden)]
	[InlineData(HttpStatusCode.NotFound)]
	public async Task ARefusedHub_IsOneCachedAnswer(HttpStatusCode status)
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(status);
		IUiPermissionProvider permissions = Permissions;

		Assert.True(await permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowUiPermissions.HUB, Cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_LIST, Cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowUiPermissions.INSTANCES, Cancellation).ConfigureAwait(true));
		Assert.Single(ApiClient.Calls);
	}

	[Fact]
	public async Task AHubThatAnswers_IsNotRefusedAndHoldsTheHubPermission()
	{
		ApiClient.GetEntrypointResponse = Entrypoint([], []);
		IUiPermissionProvider permissions = Permissions;

		Assert.True(await permissions.IsGrantedAsync(WorkflowUiPermissions.HUB, Cancellation).ConfigureAwait(true));
		Assert.False(await permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).ConfigureAwait(true));
	}

	[Fact]
	public async Task ASignInThatIsNotAccepted_IsReportedAndAskedAgain()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.Unauthorized);
		IUiPermissionProvider permissions = Permissions;

		HttpRequestException first = await Assert.ThrowsAsync<HttpRequestException>(() => permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).AsTask()).ConfigureAwait(true);
		await Assert.ThrowsAsync<HttpRequestException>(() => permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).AsTask()).ConfigureAwait(true);

		Assert.Equal(HttpStatusCode.Unauthorized, first.StatusCode);
		Assert.Equal(2, ApiClient.Calls.Count);
	}

	[Fact]
	public async Task AFailedConnection_IsReportedAndAskedAgain()
	{
		ApiClient.GetEntrypointPending = Task.FromException<ApiResponse<EntrypointResponse>>(new HttpRequestException("The API is down."));
		IUiPermissionProvider permissions = Permissions;

		await Assert.ThrowsAsync<HttpRequestException>(() => permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).AsTask()).ConfigureAwait(true);
		await Assert.ThrowsAsync<HttpRequestException>(() => permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).AsTask()).ConfigureAwait(true);

		Assert.Equal(2, ApiClient.Calls.Count);
	}

	[Fact]
	public async Task ARefusalIsDropped_WhenAnotherHubIsSelected()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.Forbidden);
		IUiPermissionProvider permissions = Permissions;
		Assert.True(await permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).ConfigureAwait(true));
		ApiClient.GetEntrypointResponse = Entrypoint([WorkflowApiPolicyNames.WORKFLOWS_CONTROL], []);

		Services.GetRequiredService<WorkflowHubSelection>().Select("other");

		Assert.False(await permissions.IsGrantedAsync(WorkflowUiPermissions.HUB_REFUSED, Cancellation).ConfigureAwait(true));
		Assert.True(await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).ConfigureAwait(true));
		Assert.Equal(["entrypoint:default", "entrypoint:other"], ApiClient.Calls);
	}

	[Fact]
	public async Task SelectingAnotherHub_AsksThatHubAndTellsListeners()
	{
		IUiPermissionProvider permissions = Permissions;
		int changes = 0;
		permissions.Changed += (_, _) => changes++;
		await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).ConfigureAwait(true);

		Services.GetRequiredService<WorkflowHubSelection>().Select("other");
		await permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).ConfigureAwait(true);

		Assert.Equal(1, changes);
		Assert.Equal(["entrypoint:default", "entrypoint:other"], ApiClient.Calls);
	}

	[Fact]
	public async Task AUserWhoIsNotSignedIn_HoldsNothingAndTheApiIsNotAsked()
	{
		Authorization.SetNotAuthorized();

		Assert.False(await Permissions.IsGrantedAsync(WorkflowApiPolicyNames.WORKFLOWS_CONTROL, Cancellation).ConfigureAwait(true));
		Assert.Empty(ApiClient.Calls);
	}

	private static ApiResponse<EntrypointResponse> Entrypoint(string[] policies, string[] features) => FakeWorkflowApiClient.Ok(new EntrypointResponse
	{
		TaskHub = "default",
		Features = features.ToDictionary(static feature => feature, static _ => true, StringComparer.Ordinal),
		Authorized = policies.ToDictionary(static policy => policy, static _ => true, StringComparer.Ordinal),
	});
}
