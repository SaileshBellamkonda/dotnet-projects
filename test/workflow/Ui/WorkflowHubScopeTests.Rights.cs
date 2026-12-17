// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

public sealed partial class WorkflowHubScopeTests
{
	[Fact]
	public void ARightThatIsGranted_RendersTheContent()
	{
		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ARightThatIsMissing_ShowsAccessDenied_BuildsNoContent_AndSendsNoPageRequest()
	{
		OfferFeatures([], WorkflowApiPolicyNames.WORKFLOWS_LIST);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Contains("You do not have permission to open this page.", cut.Markup, StringComparison.Ordinal);
		Assert.Equal("workflow/hubs/orders", cut.Find("[data-testid=ui-state] a").GetAttribute("href"));
		Assert.Empty(_seen);
		Assert.Equal(["hubs", "entrypoint:orders"], ApiClient.Calls);
	}

	[Fact]
	public void ARightThatIsMissingOnAPageWithoutAHub_LinksToTheStartPage()
	{
		OfferFeatures([], WorkflowApiPolicyNames.ADMIN);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope(hub: null, [WorkflowApiPolicyNames.ADMIN]);

		Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim());
		Assert.Equal(".", cut.Find("[data-testid=ui-state] a").GetAttribute("href"));
		Assert.Empty(_seen);
	}

	[Fact]
	public void OfTwoRights_OneMissingIsEnoughToDeny()
	{
		OfferFeatures([], WorkflowApiPolicyNames.WORKFLOWS_READ);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST, WorkflowApiPolicyNames.WORKFLOWS_READ]);

		Assert.Contains("Access denied", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(_seen);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void WithNoNamedRight_TheContentIsRenderedAsBefore(bool empty)
	{
		OfferFeatures([], [.. WorkflowApiPolicyNames.All]);

		RenderScope("orders", empty ? [] : null);

		Assert.Equal(["orders"], _seen);
	}

	[Fact]
	public void UntilTheRightsAreChecked_TheScopeIsLoading_AndAMissingRightThenDeniesIt()
	{
		TaskCompletionSource<ApiResponse<EntrypointResponse>> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ApiClient.GetEntrypointPending = pending.Task;
		OfferFeatures([], WorkflowApiPolicyNames.WORKFLOWS_LIST);
		ApiResponse<EntrypointResponse> answer = ApiClient.GetEntrypointResponse;

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal("status", cut.Find("[data-testid=ui-state]").GetAttribute("role"));
		Assert.Empty(_seen);

		ApiClient.GetEntrypointPending = null;
		pending.SetResult(answer);

		cut.WaitForAssertion(() => Assert.Equal("Access denied", Assert.Single(cut.FindAll("h1")).TextContent.Trim()));
		Assert.Empty(_seen);
	}

	[Fact]
	public void ARightThatCannotBeChecked_IsNotShownAsDenied_ThePageSaysIt()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Failed<EntrypointResponse>(HttpStatusCode.ServiceUnavailable);

		IRenderedComponent<WorkflowHubScope> cut = RenderScope("orders", [WorkflowApiPolicyNames.WORKFLOWS_LIST]);

		Assert.Equal(["orders"], _seen);
		Assert.DoesNotContain("Access denied", cut.Markup, StringComparison.Ordinal);
	}
}
