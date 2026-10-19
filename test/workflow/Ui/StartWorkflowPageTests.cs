// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Bunit.TestDoubles;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

using static GoldBull.Workflow.Ui.StartForm;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers the create-then-observe round trip: a name, a start call, and where the page sends the browser next; the
/// checks of the form, the local start time, and the form filled from the address.
/// </summary>
/// <remarks>
/// The renderer hands an event to the handler on the calling thread only while it is idle; while another thread is in it, the
/// event waits its turn and the synchronous <c>Click</c>, <c>Change</c> and <c>Input</c> of bUnit return before the handler
/// has run. These tests await the asynchronous calls, which finish with the handler, and wait for the form to be shown before
/// they look at it, as the permission and copy lookups it waits for may still be running when the page is rendered.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
public sealed class StartWorkflowPageTests : WorkflowUiTestContext
{
	private static readonly TimeSpan _busyLimit = TimeSpan.FromSeconds(10);

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AReuseChoiceLeftWithoutAnInstanceId_DoesNotStopTheStart()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-id]").InputAsync("i-42").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-reuse]").ClickAsync(new()).ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-reuse-option-Failed]").ClickAsync(new()).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-start-id]").InputAsync(string.Empty).ConfigureAwait(true);

		// The choice cannot be changed while there is no id, so it is shown as not made.
		Assert.Equal("Never replace", cut.Find("[data-testid=wf-start-reuse]").TextContent.Trim());
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.NotNull(ApiClient.LastStartWorkflowRequest);
		Assert.Null(ApiClient.LastStartWorkflowRequest!.ReuseIfStatus);
		Assert.Null(ApiClient.LastStartWorkflowRequest.InstanceId);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubmittingWithAName_StartsTheWorkflowAndNavigatesToItsDetailPage()
	{
		ApiClient.StartWorkflowResponse = FakeWorkflowApiClient.Ok(new StartWorkflowResponse { InstanceId = "i-1", ExecutionId = "e-1" });

		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("start:default:Sample", ApiClient.Calls);

		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		Assert.EndsWith("/workflow/hubs/default/instances/i-1", navigation.Uri, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubmittingWithNoName_ShowsAnErrorAndNeverCallsTheApi()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("Name is required.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("start:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhenTheApiRejectsTheStart_ShowsAnErrorAndStaysOnThisPage()
	{
		ApiClient.StartWorkflowResponse = FakeWorkflowApiClient.NotFound<StartWorkflowResponse>();

		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("Could not start workflow (404).", cut.Markup, StringComparison.Ordinal);

		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		Assert.DoesNotContain("/workflow/hubs/default/instances/i-1", navigation.Uri, StringComparison.Ordinal);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubmittingWithVersionInstanceIdTagsAndStartAt_ForwardsThemAllToTheClient()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>(
			parameters => parameters.AddCascadingValue(BrowserTimeZone.CASCADE_NAME, TimeZoneInfo.Utc)));

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-version]").InputAsync("v2").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-id]").InputAsync("i-42").ConfigureAwait(true);
		await AddTagButton(cut).ClickAsync().ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-key]")[0].InputAsync("env").ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-value]")[0].InputAsync("prod").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-at]").InputAsync("2026-06-01T00:00").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		StartWorkflowRequest? request = ApiClient.LastStartWorkflowRequest;
		Assert.NotNull(request);
		Assert.Equal("Sample", request.Name);
		Assert.Equal("v2", request.Version);
		Assert.Equal("i-42", request.InstanceId);
		Assert.Equal(new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero), request.StartAt);
		Assert.NotNull(request.Tags);
		Assert.Equal("prod", request.Tags["env"]);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task RemovingATagRow_ExcludesItFromTheRequest()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await AddTagButton(cut).ClickAsync().ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-key]")[0].InputAsync("env").ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-value]")[0].InputAsync("prod").ConfigureAwait(true);
		await RemoveTagButton(cut).ClickAsync().ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Equal("Sample", ApiClient.LastStartWorkflowRequest?.Name);
		Assert.Null(ApiClient.LastStartWorkflowRequest?.Tags);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubmittingWithInvalidJsonInput_ShowsAnErrorAndNeverCallsTheApi()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await TypeJsonAsync(cut, "{not valid json").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("The input is not valid JSON.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("start:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubmittingWithAnInvalidStartAt_ShowsAnErrorAndNeverCallsTheApi()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-at]").InputAsync("not-a-date").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("Start at is not a valid date/time.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("start:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void WhenNotAuthorizedToCreate_ShowsAWarningAndRendersNoForm()
	{
		ApiClient.GetEntrypointResponse = FakeWorkflowApiClient.Ok(new EntrypointResponse
		{
			TaskHub = "default",
			Features = new Dictionary<string, bool>(StringComparer.Ordinal),
			Authorized = WorkflowApiPolicyNames.All.ToDictionary(
				policy => policy,
				policy => !string.Equals(policy, WorkflowApiPolicyNames.WORKFLOWS_CREATE, StringComparison.Ordinal),
				StringComparer.Ordinal),
		});

		// The view alone: the page refuses a user who lacks the right before the view exists, so the warning inside the view is
		// what a right that is taken away after the page was built meets.
		IRenderedComponent<StartWorkflowView> cut = Render<StartWorkflowView>();

		cut.WaitForAssertion(() => Assert.Contains("You are not authorized to start workflows.", cut.Markup, StringComparison.Ordinal), FormTimeout);
		Assert.Empty(cut.FindAll("input"));
		Assert.Empty(cut.FindAll("button"));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task SubmittingWithADuplicateTagKey_ShowsAnErrorAndNeverCallsTheApi()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await AddTagButton(cut).ClickAsync().ConfigureAwait(true);
		await AddTagButton(cut).ClickAsync().ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-key]")[0].InputAsync("env").ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-value]")[0].InputAsync("prod").ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-key]")[1].InputAsync("env").ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-value]")[1].InputAsync("test").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("Tag key 'env' is used more than once.", cut.Markup, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("start:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStartedInstanceIdWithReservedCharacters_IsEscapedInTheNavigation()
	{
		ApiClient.StartWorkflowResponse = FakeWorkflowApiClient.Ok(new StartWorkflowResponse { InstanceId = "a b#1", ExecutionId = "e-1" });

		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		BunitNavigationManager navigation = (BunitNavigationManager)Services.GetRequiredService<NavigationManager>();
		Assert.Equal("workflow/hubs/default/instances/a%20b%231", Assert.Single(navigation.History).Uri);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ALocalStartTime_IsSentInUtc()
	{
		TimeZoneInfo zone = TimeZoneInfo.CreateCustomTimeZone("test+05:30", new TimeSpan(5, 30, 0), "UTC+5:30", "UTC+5:30");
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>(
			parameters => parameters.AddCascadingValue(BrowserTimeZone.CASCADE_NAME, zone)));

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-at]").InputAsync("2026-06-01T10:00").ConfigureAwait(true);
		Assert.Contains("That is 2026-06-01 04:30 UTC.", cut.Markup, StringComparison.Ordinal);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Equal(new DateTimeOffset(2026, 6, 1, 4, 30, 0, TimeSpan.Zero), ApiClient.LastStartWorkflowRequest?.StartAt);
	}

	[Theory]
	[InlineData("a:b", "x", "Tag key 'a:b' cannot contain ':'.")]
	[InlineData("", "x", "The tag value 'x' needs a key.")]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task ATagTheApiWouldRefuse_IsRefusedByTheForm(string key, string value, string expected)
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await AddTagButton(cut).ClickAsync().ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-key]")[0].InputAsync(key).ConfigureAwait(true);
		await cut.FindAll("[data-testid=wf-start-tag-value]")[0].InputAsync(value).ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains(expected, cut.Find("[data-testid=wf-tag-error]").TextContent, StringComparison.Ordinal);
		Assert.DoesNotContain(ApiClient.Calls, call => call.StartsWith("start:", StringComparison.Ordinal));
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnInstanceNamedInTheAddress_FillsTheForm()
	{
		CopyableInstance();

		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.Contains("get:default:i-1", ApiClient.Calls);
		AssertTheCopyWasStarted();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AnInstanceStillBeingRead_ShowsNoFormAndStartsTheCopyOnceItIsRead()
	{
		TaskCompletionSource<ApiResponse<WorkflowInstanceResponse>> reading = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CopyableInstance();
		ApiClient.GetWorkflowPending = reading.Task;

		IRenderedComponent<StartWorkflowPage> cut = Render<StartWorkflowPage>();

		cut.WaitForAssertion(() => Assert.Contains("get:default:i-1", ApiClient.Calls), FormTimeout);
		Assert.Empty(cut.FindAll("[data-testid=wf-start-submit]"));
		reading.SetResult(ApiClient.GetWorkflowResponse);
		await StartButton(WaitForTheForm(cut)).ClickAsync().ConfigureAwait(true);

		AssertTheCopyWasStarted();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task AStartClickedWhileTheRendererIsBusy_IsHandledOnceTheRendererIsFree()
	{
		CopyableInstance();
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		using BusyRenderer busy = await KeepTheRendererBusyAsync().ConfigureAwait(true);

		Task click = StartButton(cut).ClickAsync();

		// The click waits its turn: nothing has been handled and the click is not done, which is what the synchronous Click does not tell.
		Assert.False(click.IsCompleted);
		Assert.Null(ApiClient.LastStartWorkflowRequest);
		await busy.FreeAsync().ConfigureAwait(true);
		await click.ConfigureAwait(true);

		AssertTheCopyWasStarted();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public void AnInstanceThatCannotBeRead_LeavesTheFormUsableAndSaysSo()
	{
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/start?from=gone");

		IRenderedComponent<StartWorkflowPage> cut = Render<StartWorkflowPage>();

		cut.WaitForAssertion(() => Assert.Contains("Could not read the workflow to copy (404).", cut.Markup, StringComparison.Ordinal), FormTimeout);
		Assert.NotEmpty(cut.FindAll("input"));
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhereTheApiKnowsHiddenInstances_TheStartCarriesTheChoiceAndNothingElseChanges(bool hidden)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());
		IElement check = cut.Find("[data-testid=wf-start-hidden]");
		Assert.Equal("false", check.GetAttribute("aria-checked"));
		string note = cut.Find("[id='" + check.GetAttribute("aria-describedby") + "']").TextContent;
		Assert.Contains("opened by its id", note, StringComparison.Ordinal);

		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-start-id]").InputAsync("i-42").ConfigureAwait(true);
		if (hidden)
		{
			await cut.Find("[data-testid=wf-start-hidden]").ClickAsync().ConfigureAwait(true);
		}

		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		StartWorkflowRequest? request = ApiClient.LastStartWorkflowRequest;
		Assert.NotNull(request);
		Assert.Equal(hidden, request.IsHidden);
		Assert.Equal("Sample", request.Name);
		Assert.Equal("i-42", request.InstanceId);
		Assert.Null(request.Version);
		Assert.Null(request.Input);
		Assert.Null(request.Tags);
		Assert.Null(request.StartAt);
		Assert.Null(request.ReuseIfStatus);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCopyOfAnInstance_StartsHiddenAsItsSourceIs_AndSaysSo(bool sourceHidden)
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		CopyableInstance(sourceHidden);

		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		Assert.Equal(sourceHidden ? "true" : "false", cut.Find("[data-testid=wf-start-hidden]").GetAttribute("aria-checked"));
		Assert.Equal(sourceHidden ? 1 : 0, cut.FindAll("[data-testid=wf-start-hidden-copied]").Count);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);
		Assert.Equal(sourceHidden, ApiClient.LastStartWorkflowRequest!.IsHidden);
		AssertTheCopyWasStarted();
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task TheCopyOfAHiddenInstance_CanStillBeStartedVisible()
	{
		OfferFeatures([WorkflowApiFeatureNames.WORKFLOW_HIDDEN]);
		CopyableInstance(hidden: true);
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		await cut.Find("[data-testid=wf-start-hidden]").ClickAsync().ConfigureAwait(true);

		Assert.Empty(cut.FindAll("[data-testid=wf-start-hidden-copied]"));
		await StartButton(cut).ClickAsync().ConfigureAwait(true);
		Assert.False(ApiClient.LastStartWorkflowRequest!.IsHidden);
	}

	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task WhereTheApiDoesNotKnowHiddenInstances_NothingIsOfferedAndTheStartIsVisible()
	{
		IRenderedComponent<StartWorkflowPage> cut = WaitForTheForm(Render<StartWorkflowPage>());

		Assert.Empty(cut.FindAll("[data-testid=wf-start-hidden]"));
		await cut.Find("[data-testid=wf-start-name]").InputAsync("Sample").ConfigureAwait(true);
		await StartButton(cut).ClickAsync().ConfigureAwait(true);

		Assert.False(ApiClient.LastStartWorkflowRequest!.IsHidden);
	}

	// The renderer runs what is handed to it at once, on the thread that hands it over, while it is idle. Keeping it busy takes a
	// thread that waits, so it gets one of its own rather than one of the pool.
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The gate is handed to the BusyRenderer, which the test disposes.")]
	private async Task<BusyRenderer> KeepTheRendererBusyAsync()
	{
		CancellationToken cancellationToken = Xunit.TestContext.Current.CancellationToken;
		ManualResetEventSlim gate = new();
		TaskCompletionSource started = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task blocked = Task.Factory.StartNew(
			() => Renderer.Dispatcher.InvokeAsync(() =>
			{
				started.SetResult();
				gate.Wait(_busyLimit, cancellationToken);
			}),
			cancellationToken,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default).Unwrap();
		await started.Task.WaitAsync(_busyLimit, cancellationToken).ConfigureAwait(true);

		return new BusyRenderer(blocked, gate);
	}

	// An instance the address names, for the form to start a copy of.
	private void CopyableInstance(bool hidden = false)
	{
		ApiClient.GetWorkflowResponse = FakeWorkflowApiClient.Ok(new WorkflowInstanceResponse
		{
			InstanceId = "i-1",
			Name = "Order",
			Version = "v3",
			Status = "Completed",
			Input = """{"orderId":42}""",
			IsHidden = hidden,
			Tags = new Dictionary<string, string>(StringComparer.Ordinal) { ["env"] = "prod" },
			CreatedTime = DateTimeOffset.UtcNow,
			LastUpdatedTime = DateTimeOffset.UtcNow,
		});
		Services.GetRequiredService<NavigationManager>().NavigateTo("workflow/hubs/default/start?from=i-1");
	}

	private void AssertTheCopyWasStarted()
	{
		StartWorkflowRequest? request = ApiClient.LastStartWorkflowRequest;
		Assert.NotNull(request);
		Assert.Equal("Order", request.Name);
		Assert.Equal("v3", request.Version);
		Assert.Null(request.InstanceId);
		Assert.Equal(42, request.Input!.Value.GetProperty("orderId").GetInt32());
		Assert.Equal("prod", request.Tags!["env"]);
	}

	private static IElement AddTagButton(IRenderedComponent<StartWorkflowPage> cut)
		=> cut.Find("[data-testid=wf-start-add-tag]");

	private static IElement RemoveTagButton(IRenderedComponent<StartWorkflowPage> cut)
		=> cut.Find("[data-testid=wf-start-remove-tag]");

	/// <summary>A renderer that something holds until <see cref="FreeAsync"/> lets it go.</summary>
	private sealed class BusyRenderer(Task blocked, ManualResetEventSlim gate) : IDisposable
	{
		public async Task FreeAsync()
		{
			gate.Set();
			await blocked.ConfigureAwait(true);
		}

		public void Dispose() => gate.Dispose();
	}
}
