// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers signalling and calling an entity and the number of entities, each only with its feature and permissions.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class EntityOperationTests : WorkflowUiTestContext
{
	private static readonly string[] _operationFeatures = [WorkflowApiFeatureNames.ENTITY_SIGNAL, WorkflowApiFeatureNames.ENTITY_CALL];

	[Fact]
	public void WithoutTheFeatures_NeitherFormShows()
	{
		OfferFeatures([]);
		Entity();

		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		Assert.Empty(cut.FindAll(".wf-entity-signal"));
		Assert.Empty(cut.FindAll(".wf-entity-call"));
	}

	[Theory]
	[InlineData(WorkflowApiPolicyNames.ENTITIES_SIGNAL, false, false)]
	[InlineData(WorkflowApiPolicyNames.WORKFLOWS_CREATE, true, false)]
	[InlineData(null, true, true)]
	public void EachForm_NeedsItsPermissions(string? denied, bool signal, bool call)
	{
		OfferFeatures(_operationFeatures, denied is null ? [] : [denied]);
		Entity();

		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		Assert.Equal(signal ? 1 : 0, cut.FindAll(".wf-entity-signal").Count);
		Assert.Equal(call ? 1 : 0, cut.FindAll(".wf-entity-call").Count);
	}

	[Fact]
	public async Task AnEntityThatIsNotThere_CanStillBeSignalled()
	{
		OfferFeatures(_operationFeatures);
		ApiClient.GetEntityResponse = FakeWorkflowApiClient.NotFound<EntityResponse>();

		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		Assert.Contains("Could not load entity (404).", cut.Markup, StringComparison.Ordinal);
		await cut.Find("[data-testid=wf-signal-operation]").InputAsync("increment").ConfigureAwait(true);
		await TypeJsonAsync(cut.FindComponent<EntitySignalForm>(), "5").ConfigureAwait(true);
		await Button(cut, "Send signal").ClickAsync().ConfigureAwait(true);

		Assert.Contains("signal:default:counter:a:increment", ApiClient.Calls);
		Assert.Equal(5, ApiClient.LastSignalEntityRequest!.Input!.Value.GetInt32());
		Assert.Null(ApiClient.LastSignalEntityRequest.DeliverAt);
		cut.WaitForAssertion(() => Assert.Contains("Signal 'increment' sent.", cut.Markup, StringComparison.Ordinal));
	}

	[Fact]
	public void ASignalWithoutAnOperation_IsNotSent()
	{
		OfferFeatures(_operationFeatures);
		Entity();
		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		Button(cut, "Send signal").Click();

		Assert.Contains("An operation is required.", cut.Markup, StringComparison.Ordinal);
		Assert.Null(ApiClient.LastSignalEntityRequest);
	}

	[Fact]
	public void ACall_ShowsTheReplyOfItsInstance()
	{
		OfferFeatures(_operationFeatures);
		Entity();
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "call-1",
			Name = "EntityCall",
			Status = "Completed",
			Output = """{"total":12}""",
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		cut.Find("[data-testid=wf-call-operation]").Input("get");
		Button(cut, "Call").Click();

		cut.WaitForAssertion(() => Assert.Contains("total", cut.Find(".wf-call-reply").TextContent, StringComparison.Ordinal));
		Assert.Contains("call:default:counter:a:get", ApiClient.Calls);
		Assert.Null(ApiClient.LastCallEntityRequest!.Input);
		Assert.Contains(cut.FindAll(".wf-call-result a"), static link => link.GetAttribute("href") == "workflow/hubs/default/instances/call-1");
		Assert.Empty(LiveService.Following);
	}

	[Fact]
	public void AReplyThatIsAwaited_IsFollowedEvenWhenTheUserChoseOff()
	{
		OfferFeatures(_operationFeatures);
		Entity();
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "call-1",
			Name = "EntityCall",
			Status = "Running",
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		cut.Find("[data-testid=wf-call-operation]").Input("get");
		Button(cut, "Call").Click();

		cut.WaitForAssertion(() => Assert.Equal(["default:call-1"], LiveService.Following));
		Assert.True(LiveService.OptionsOf("call-1")?.PollsWhenOff);
		Assert.Contains("Waiting for the reply", cut.Markup, StringComparison.Ordinal);
	}

	[Fact]
	public void ACallThatNoWorkerRuns_SaysSo()
	{
		OfferFeatures(_operationFeatures);
		Entity();
		ApiClient.CallEntityResponse = FakeWorkflowApiClient.Status<StartWorkflowResponse>(HttpStatusCode.NotImplemented);
		IRenderedComponent<EntityDetailPage> cut = RenderEntity();

		cut.Find("[data-testid=wf-call-operation]").Input("get");
		Button(cut, "Call").Click();

		cut.WaitForAssertion(() => Assert.Contains("Could not call the entity (501).", cut.Markup, StringComparison.Ordinal));
		Assert.Empty(LiveService.Following);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void TheNumberOfEntities_IsAskedAndShownOnlyWithItsFeature(bool offered)
	{
		OfferFeatures(offered ? [WorkflowApiFeatureNames.ENTITY_QUERY, WorkflowApiFeatureNames.ENTITY_COUNT] : [WorkflowApiFeatureNames.ENTITY_QUERY]);
		ApiClient.ListEntitiesResponse = WithTotal(new EntityPageResponse { Entities = [] }, 7);

		IRenderedComponent<EntityListPage> cut = Render<EntityListPage>();

		string[] shown = offered ? ["7 entities"] : [];
		Assert.Equal(offered ? (bool?)true : null, ApiClient.LastListEntitiesIncludeTotal);
		Assert.Equal(shown, cut.FindAll(".wf-total").Select(static total => total.TextContent.Trim()));
	}

	private void Entity() => ApiClient.GetEntityResponse = FakeWorkflowApiClient.Ok(new EntityResponse
	{
		InstanceId = "@counter@a",
		Name = "counter",
		Key = "a",
		LastModifiedTime = DateTimeOffset.UtcNow,
	});

	private IRenderedComponent<EntityDetailPage> RenderEntity() => Render<EntityDetailPage>(parameters => parameters
		.Add(page => page.EntityName, "counter")
		.Add(page => page.EntityKey, "a"));

	private static IElement Button(IRenderedComponent<EntityDetailPage> cut, string text)
		=> cut.FindAll("button").Single(button => button.TextContent.Trim() == text);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope",
		Justification = "Ownership transfers to the returned ApiResponse<T>.")]
	private static ApiResponse<EntityPageResponse> WithTotal(EntityPageResponse page, long total)
	{
		HttpResponseMessage message = new(HttpStatusCode.OK) { RequestMessage = new HttpRequestMessage() };
		message.Headers.Add("X-Total-Count", total.ToString(CultureInfo.InvariantCulture));

		return new(message, page, new RefitSettings());
	}
}
