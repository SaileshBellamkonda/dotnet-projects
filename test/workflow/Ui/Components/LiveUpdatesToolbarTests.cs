// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using GoldBull.Workflow.Ui.Live;

using Microsoft.AspNetCore.Components;

namespace GoldBull.Workflow.Ui.Components;

/// <summary>
/// Covers <see cref="LiveUpdatesToolbar"/>: what it offers, what it says about the state of the live service, and what
/// choosing does.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LiveUpdatesToolbarTests : WorkflowUiTestContext
{
	[Fact]
	public void WithoutAFollowedInstance_OnlyRefreshIsOffered()
	{
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar(following: false);

		Assert.Equal(["Refresh"], cut.FindAll("button").Select(static button => button.TextContent.Trim()));
		Assert.Empty(cut.FindAll("[data-testid=wf-live-choice]"));
		Assert.Empty(cut.FindAll("[role='status']"));
	}

	[Fact]
	public void TheToolbar_IsAGroupWithAName()
	{
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();

		Assert.Equal("Updates", cut.Find(".wf-live-toolbar").GetAttribute("aria-label"));
		Assert.Equal("group", cut.Find(".wf-live-toolbar").GetAttribute("role"));
	}

	[Fact]
	public void TheChoice_IsLabelledAndOffersLiveWhereTheStreamIsOffered()
	{
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Live, WorkflowLiveChoice.Live, pushAvailable: true));

		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();

		IElement trigger = cut.Find("[data-testid=wf-live-choice]");
		Assert.Equal("Update", cut.Find($"label[for='{trigger.Id}']").TextContent);
		Assert.Equal(["live", "1s", "2s", "5s", "10s", "30s", "off"], OfferedKeys(cut));
		Assert.Equal("live", SelectedKey(cut));
	}

	[Fact]
	public void TheChoice_LeavesLiveOutWhereTheStreamIsNotOffered_AndShowsTheDefaultIntervalForIt()
	{
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Polling, WorkflowLiveChoice.Live, pushAvailable: false, interval: TimeSpan.FromSeconds(2)));

		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();

		Assert.Equal(["1s", "2s", "5s", "10s", "30s", "off"], OfferedKeys(cut));
		Assert.Equal("2s", SelectedKey(cut));
	}

	[Theory]
	[InlineData("5s")]
	[InlineData("off")]
	public void TheChoiceTheUserMade_IsTheOneSelected(string key)
	{
		Assert.True(WorkflowLiveChoice.TryParse(key, out WorkflowLiveChoice? choice));
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Polling, choice, interval: choice.Interval));

		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();

		Assert.Equal(key, SelectedKey(cut));
	}

	[Theory]
	[InlineData("10s")]
	[InlineData("off")]
	[InlineData("live")]
	public async Task Choosing_TellsTheService(string key)
	{
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();
		IRenderedComponent<Lumeo.Select> select = cut.FindComponent<Lumeo.Select>();

		await cut.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync(key)).ConfigureAwait(true);

		Assert.Equal(key, Assert.Single(LiveService.Choices).Key);
	}

	[Fact]
	public async Task ValuesThatAreNoChoice_AreIgnored()
	{
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();
		IRenderedComponent<Lumeo.Select> select = cut.FindComponent<Lumeo.Select>();

		await cut.InvokeAsync(() => select.Instance.ValueChanged.InvokeAsync("7s")).ConfigureAwait(true);

		Assert.Empty(LiveService.Choices);
	}

	[Theory]
	[InlineData(WorkflowLiveMode.Live, null, "Live", "Live updates: Live, changes appear as they happen")]
	[InlineData(WorkflowLiveMode.Polling, 2, "Polling 2 s", "Live updates: Polling every 2 seconds")]
	[InlineData(WorkflowLiveMode.Polling, 30, "Polling 30 s", "Live updates: Polling every 30 seconds")]
	[InlineData(WorkflowLiveMode.Polling, 1, "Polling 1 s", "Live updates: Polling every 1 second")]
	[InlineData(WorkflowLiveMode.Paused, null, "Paused", "Live updates: Paused while this tab is hidden")]
	[InlineData(WorkflowLiveMode.Off, null, "Off", "Live updates: Off, use Refresh to read again")]
	[InlineData(WorkflowLiveMode.Reconnecting, 2, "Reconnecting", "Live updates: Reconnecting, polling every 2 seconds meanwhile")]
	[InlineData(WorkflowLiveMode.Connecting, null, "Connecting", "Live updates: Connecting")]
	[InlineData(WorkflowLiveMode.SignInRequired, null, "Sign in again", "Live updates: Stopped, sign in again")]
	public void TheChip_SaysWhatIsGoingOn_AndHasAnAccessibleName(WorkflowLiveMode mode, int? seconds, string label, string name)
	{
		LiveService.Show(FakeWorkflowLiveService.Describe(mode, WorkflowLiveChoice.Live, interval: seconds is { } value ? TimeSpan.FromSeconds(value) : null));

		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();

		IElement chip = cut.Find("[role='status']");
		Assert.Equal(label, chip.TextContent.Trim());
		Assert.Equal(name, chip.GetAttribute("aria-label"));
	}

	[Fact]
	public void WhenNothingIsFollowedByTheService_ThereIsNoChip()
	{
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Idle, WorkflowLiveChoice.Live));

		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();

		Assert.Empty(cut.FindAll("[role='status']"));
		Assert.Single(cut.FindAll("[data-testid=wf-live-choice]"));
	}

	[Fact]
	public void TheChip_FollowsTheState()
	{
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Connecting, WorkflowLiveChoice.Live));
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();
		Assert.Equal("Connecting", cut.Find("[role='status']").TextContent.Trim());

		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Live, WorkflowLiveChoice.Live));

		cut.WaitForAssertion(() => Assert.Equal("Live", cut.Find("[role='status']").TextContent.Trim()));
	}

	[Fact]
	public void TheToolbar_AsksTheServiceToReadWhatTheBrowserRemembers_Once()
	{
		RenderToolbar();

		Assert.Equal(1, LiveService.Initializations);
	}

	[Fact]
	public async Task Refresh_CallsBack_AndIsDisabledWhileARefreshRuns()
	{
		int refreshed = 0;
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar(onRefresh: () => refreshed++);

		await cut.InvokeAsync(() => cut.Find("button").Click()).ConfigureAwait(true);
		Assert.Equal(1, refreshed);

		cut.Render(parameters => parameters.Add(toolbar => toolbar.Refreshing, true));
		Assert.True(cut.Find("button").HasAttribute("disabled"));
	}

	[Fact]
	public async Task LeavingThePage_StopsListeningToTheService()
	{
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Live, WorkflowLiveChoice.Live));
		IRenderedComponent<LiveUpdatesToolbar> cut = RenderToolbar();
		Assert.NotNull(cut.Find("[role='status']"));
		await DisposeComponentsAsync().ConfigureAwait(true);

		// A state that arrives after the page is gone changes nothing and throws nothing.
		LiveService.Show(FakeWorkflowLiveService.Describe(WorkflowLiveMode.Off, WorkflowLiveChoice.Off));
	}

	private static string? SelectedKey(IRenderedComponent<LiveUpdatesToolbar> cut)
		=> Options(cut).Where(static option => option.GetAttribute("aria-selected") == "true").Select(KeyOf).SingleOrDefault();

	private static IReadOnlyList<string> OfferedKeys(IRenderedComponent<LiveUpdatesToolbar> cut)
		=> [.. Options(cut).Select(KeyOf)];

	private static string KeyOf(IElement option) => option.GetAttribute("data-testid")!["wf-live-option-".Length..];

	// The items are drawn only while the list of choices is open.
	private static IReadOnlyList<IElement> Options(IRenderedComponent<LiveUpdatesToolbar> cut)
	{
		if (cut.FindAll("[role=option]").Count == 0)
		{
			cut.Find("[data-testid=wf-live-choice]").Click();
		}

		return [.. cut.FindAll("[role=option]")];
	}

	private IRenderedComponent<LiveUpdatesToolbar> RenderToolbar(bool following = true, Action? onRefresh = null)
		=> Render<LiveUpdatesToolbar>(parameters => parameters
			.Add(toolbar => toolbar.Following, following)
			.Add(toolbar => toolbar.OnRefresh, EventCallback.Factory.Create(this, onRefresh ?? (static () => { }))));
}
