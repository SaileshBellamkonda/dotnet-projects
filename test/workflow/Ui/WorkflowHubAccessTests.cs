// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the list of hubs a user may use: what it says for each answer of the API, that it is read once for the tab, and
/// which hub it leads a user to.
/// </summary>
/// <remarks>
/// The fake API lists one hub, <c>default</c>, and the test user is signed in, so a test that wants more sets
/// <see cref="FakeWorkflowApiClient.ListHubsResponse"/> itself.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubAccessTests : WorkflowUiTestContext
{
	private static CancellationToken Cancellation => Xunit.TestContext.Current.CancellationToken;

	private WorkflowHubAccess Access => Services.GetRequiredService<WorkflowHubAccess>();

	[Fact]
	public async Task ASignedInUser_IsToldTheHubsTheApiListsInItsOrder()
	{
		ListsHubs("orders", "billing");

		WorkflowHubList list = await Access.GetAsync(Cancellation);

		Assert.Equal(WorkflowHubListStatus.Listed, list.Status);
		Assert.Equal(["orders", "billing"], list.Hubs);
	}

	[Fact]
	public async Task AListedNameThatNoAddressCanHold_IsLeftOut()
	{
		ListsHubs("orders", "a/b", "..", string.Empty, "billing");

		WorkflowHubList list = await Access.GetAsync(Cancellation);

		Assert.Equal(["orders", "billing"], list.Hubs);
	}

	[Fact]
	public async Task AnEmptyList_IsListedWithNoHubs()
	{
		ListsHubs();

		WorkflowHubList list = await Access.GetAsync(Cancellation);

		Assert.Equal(WorkflowHubListStatus.Listed, list.Status);
		Assert.Empty(list.Hubs);
	}

	[Fact]
	public async Task AForbiddenList_IsNotListable_AndKept()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);

		WorkflowHubList first = await Access.GetAsync(Cancellation);
		WorkflowHubList second = await Access.GetAsync(Cancellation);

		Assert.Equal(WorkflowHubListStatus.NotListable, first.Status);
		Assert.Empty(first.Hubs);
		Assert.Equal(WorkflowHubListStatus.NotListable, second.Status);
		Assert.Single(ApiClient.Calls, static call => call == "hubs");
	}

	[Fact]
	public async Task ASignInTheApiRefuses_IsUnavailable_AndAskedAgain()
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Unauthorized);

		WorkflowHubList first = await Access.GetAsync(Cancellation);
		WorkflowHubList second = await Access.GetAsync(Cancellation);

		Assert.Equal(WorkflowHubListStatus.Unavailable, first.Status);
		Assert.Equal(WorkflowHubListStatus.Unavailable, second.Status);
		Assert.Equal(2, ApiClient.Calls.Count(static call => call == "hubs"));
	}

	[Fact]
	public async Task AnApiThatCannotBeReached_IsUnavailable_AndAskedAgain()
	{
		ApiClient.ListHubsPending = Task.FromException<ApiResponse<HubListResponse>>(new HttpRequestException("The API is down."));

		WorkflowHubList first = await Access.GetAsync(Cancellation);
		WorkflowHubList second = await Access.GetAsync(Cancellation);

		Assert.Equal(WorkflowHubListStatus.Unavailable, first.Status);
		Assert.Equal(WorkflowHubListStatus.Unavailable, second.Status);
		Assert.Equal(2, ApiClient.Calls.Count(static call => call == "hubs"));
	}

	[Fact]
	public async Task AUserWhoIsNotSignedIn_IsSignedOut_AndTheApiIsNotAsked()
	{
		Authorization.SetNotAuthorized();

		WorkflowHubList list = await Access.GetAsync(Cancellation);

		Assert.Equal(WorkflowHubListStatus.SignedOut, list.Status);
		Assert.Empty(list.Hubs);
		Assert.Empty(ApiClient.Calls);
	}

	[Fact]
	public async Task TheList_IsReadOnceForTheScope_AndWhoeverAsksWhileItIsReadSharesIt()
	{
		TaskCompletionSource<ApiResponse<HubListResponse>> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
		ApiClient.ListHubsPending = pending.Task;

		Task<WorkflowHubList> first = Access.GetAsync(Cancellation).AsTask();
		Task<WorkflowHubList> second = Access.GetAsync(Cancellation).AsTask();
		pending.SetResult(ApiClient.ListHubsResponse);
		WorkflowHubList third = await Access.GetAsync(Cancellation);

		Assert.Equal(["default"], (await first.ConfigureAwait(true)).Hubs);
		Assert.Equal(["default"], (await second.ConfigureAwait(true)).Hubs);
		Assert.Equal(["default"], third.Hubs);
		Assert.Single(ApiClient.Calls, static call => call == "hubs");
	}

	[Fact]
	public async Task TheList_IsDropped_WhenTheSignInChanges()
	{
		ListsHubs("orders");
		await Access.GetAsync(Cancellation);

		Authorization.SetAuthorized("another");
		ListsHubs("billing");
		WorkflowHubList list = await Access.GetAsync(Cancellation);

		Assert.Equal(["billing"], list.Hubs);
		Assert.Equal(2, ApiClient.Calls.Count(static call => call == "hubs"));
	}

	[Fact]
	public void TheReadOfTheList_IsGivenTenSeconds()
		=> Assert.Equal(TimeSpan.FromSeconds(10), Access.ReadTimeout);

	[Fact]
	public async Task AReadThatTakesTooLong_IsUnavailable_AndAskedAgain()
	{
		// An API that stays silent, whatever the token says.
		ApiClient.ListHubsPending = new TaskCompletionSource<ApiResponse<HubListResponse>>().Task;
		using WorkflowHubAccess access = new(Services.GetRequiredService<AuthenticationStateProvider>(), Services)
		{
			ReadTimeout = TimeSpan.FromMilliseconds(50),
		};

		WorkflowHubList first = await access.GetAsync(Cancellation).AsTask().WaitAsync(TimeSpan.FromSeconds(5), Cancellation);
		WorkflowHubList second = await access.GetAsync(Cancellation).AsTask().WaitAsync(TimeSpan.FromSeconds(5), Cancellation);

		Assert.Equal(WorkflowHubListStatus.Unavailable, first.Status);
		Assert.Equal(WorkflowHubListStatus.Unavailable, second.Status);
		Assert.Equal(2, ApiClient.Calls.Count(static call => call == "hubs"));
	}

	[Fact]
	public async Task TheDiscoveryOfAHub_IsNotAskedFirst()
	{
		ListsHubs("orders");

		await Access.GetAsync(Cancellation);

		Assert.Equal(["hubs"], ApiClient.Calls);
	}

	[Theory]
	[InlineData("orders", "orders,billing", "orders")]
	[InlineData("elsewhere", "orders,default", "default")]
	[InlineData(null, "orders,default", "default")]
	[InlineData("elsewhere", "orders,billing", "orders")]
	[InlineData("..", "orders,default", "default")]
	public async Task TheHubToStartWith_IsTheRememberedOneIfListed_ElseTheConfiguredOneIfListed_ElseTheFirst(string? remembered, string listed, string expected)
	{
		ArgumentNullException.ThrowIfNull(listed);
		ListsHubs(listed.Split(','));

		Assert.Equal(expected, await Selection.ChooseAsync(Access, remembered, Cancellation));
	}

	[Fact]
	public async Task AnEmptyList_ChoosesNoHub()
	{
		ListsHubs();

		Assert.Null(await Selection.ChooseAsync(Access, "orders", Cancellation));
	}

	[Theory]
	[InlineData("orders", "orders")]
	[InlineData("a b#c", "a b#c")]
	[InlineData(null, "default")]
	[InlineData("", "default")]
	[InlineData("..", "default")]
	[InlineData("a/b", "default")]
	public async Task WithoutAList_TheHubToStartWith_IsTheRememberedOneWhenValid_ElseTheConfiguredOne(string? remembered, string expected)
	{
		ApiClient.ListHubsResponse = FakeWorkflowApiClient.Failed<HubListResponse>(HttpStatusCode.Forbidden);

		Assert.Equal(expected, await Selection.ChooseAsync(Access, remembered, Cancellation));
	}

	[Fact]
	public async Task WhenTheListCannotBeRead_TheHubToStartWith_IsTheRememberedOneWhenValid_ElseTheConfiguredOne()
	{
		ApiClient.ListHubsPending = Task.FromException<ApiResponse<HubListResponse>>(new HttpRequestException("The API is down."));

		Assert.Equal("orders", await Selection.ChooseAsync(Access, "orders", Cancellation));
		Assert.Equal("default", await Selection.ChooseAsync(Access, null, Cancellation));
	}

	private WorkflowHubSelection Selection => Services.GetRequiredService<WorkflowHubSelection>();

	private void ListsHubs(params string[] hubs)
		=> ApiClient.ListHubsResponse = FakeWorkflowApiClient.Ok(new HubListResponse { Hubs = [.. hubs.Select(static hub => new HubResponse { Name = hub })] });
}
