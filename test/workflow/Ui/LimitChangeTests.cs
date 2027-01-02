// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what the limit and fairness tabs change: what is refused before it is sent, what the API refuses, the questions
/// asked first and the answers that arrive after the tab is gone.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LimitChangeTests : WorkflowUiTestContext
{
	private const string ALERT = "[data-testid=wf-alert]";

	[Theory]
	[InlineData(HttpStatusCode.NotImplemented, "This task hub offers no limits")]
	[InlineData(HttpStatusCode.Forbidden, "Access denied")]
	[InlineData(HttpStatusCode.InternalServerError, "Could not read what runs under the limits (500).")]
	public void AFailedUsageRead_IsTheStateOfTheList(HttpStatusCode status, string expected)
	{
		OneLimit();
		LimitClient.Refusals["get"] = status;

		IRenderedComponent<LimitListView> cut = RenderLimits();

		cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup, StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("tbody tr"));
	}

	[Fact]
	public void ALimitNothingKnowsYet_IsListedWithNothingRunning()
	{
		OneLimit();
		LimitClient.Refusals["get"] = HttpStatusCode.NotFound;

		IRenderedComponent<LimitListView> cut = RenderLimits();

		cut.WaitForAssertion(() => Assert.Single(cut.FindAll("tbody tr")));
		Assert.Empty(cut.FindAll("details"));
		Assert.Contains("0", cut.FindAll("tbody tr td").Select(static cell => cell.TextContent.Trim()));
	}

	[Fact]
	public void UsageWithoutAKey_IsShownAsSuch()
	{
		OneLimit();
		LimitClient.LimitUsage =
		[
			new() { Name = "mail", Key = "tenant-a", IsDefined = true, Running = 1 },
			new() { Name = "mail", IsDefined = true, Running = 2 },
		];

		IRenderedComponent<LimitListView> cut = RenderLimits();

		cut.WaitForAssertion(() => Assert.Contains("(no key)", cut.Find("details").TextContent, StringComparison.Ordinal));
	}

	[Fact]
	public async Task Change_FillsTheFormAndCancelEmptiesIt()
	{
		OneLimit();
		IRenderedComponent<LimitListView> cut = RenderLimits();
		cut.WaitForElement("[aria-label='Change mail']");

		await cut.Find("[aria-label='Change mail']").ClickAsync(new()).ConfigureAwait(true);

		Assert.Equal("mail", cut.Find("[data-testid=wf-limit-name]").GetAttribute("value"));
		Assert.Equal("10", cut.Find("[data-testid=wf-limit-concurrent]").GetAttribute("value"));
		Assert.Equal("00:01:00", cut.Find("[data-testid=wf-limit-period]").GetAttribute("value"));
		Assert.Contains("Change a limit", cut.Markup, StringComparison.Ordinal);

		await cut.Find("[data-testid=wf-limit-cancel]").ClickAsync(new()).ConfigureAwait(true);

		Assert.Contains("Add a limit", cut.Markup, StringComparison.Ordinal);
		Assert.Empty(cut.FindAll("[data-testid=wf-limit-cancel]"));
	}

	[Theory]
	[InlineData("name", " ", "A name is required.")]
	[InlineData("concurrent", "0", "whole numbers of at least 1")]
	[InlineData("permits", "many", "whole numbers of at least 1")]
	[InlineData("period", "5", "The period is not a duration.")]
	[InlineData("burst", "0", "The burst is a whole number of at least 1.")]
	public async Task AnEntryTheFormCannotExpress_IsNotSent(string field, string value, string expected)
	{
		IRenderedComponent<LimitListView> cut = RenderLimits();
		cut.WaitForElement("[data-testid=wf-limit-save]");
		await cut.Find("[data-testid=wf-limit-name]").InputAsync("mail").ConfigureAwait(true);
		await cut.Find($"[data-testid=wf-limit-{field}]").InputAsync(value).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-limit-save]").ClickAsync(new()).ConfigureAwait(true);

		Assert.Contains(expected, cut.Find(ALERT).TextContent, StringComparison.Ordinal);
		Assert.Empty(LimitClient.SavedLimits);
	}

	[Fact]
	public async Task ARefusedSave_KeepsTheEntry()
	{
		LimitClient.Refusals["set"] = HttpStatusCode.Conflict;
		IRenderedComponent<LimitListView> cut = RenderLimits();
		cut.WaitForElement("[data-testid=wf-limit-save]");
		await cut.Find("[data-testid=wf-limit-name]").InputAsync("mail").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-limit-burst]").InputAsync(string.Empty).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-limit-save]").ClickAsync(new()).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("Could not save the limit (409).", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
		Assert.Equal("mail", cut.Find("[data-testid=wf-limit-name]").GetAttribute("value"));
		Assert.Equal(1, Assert.Single(LimitClient.SavedLimits).Burst);
	}

	[Theory]
	[InlineData(null, "Deleted limit 'mail'.")]
	[InlineData(HttpStatusCode.Conflict, "Could not delete the limit (409).")]
	public async Task Delete_AsksFirstAndSaysHowItEnded(HttpStatusCode? refusal, string expected)
	{
		OneLimit();
		if (refusal is { } status)
		{
			LimitClient.Refusals["delete"] = status;
		}

		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<LimitListView> cut = RenderLimits();
		cut.WaitForElement("[aria-label='Delete mail']");

		// The click ends only when the question it asks is answered
		Task click = cut.Find("[aria-label='Delete mail']").ClickAsync(new());
		Assert.DoesNotContain("delete:default:mail", LimitClient.Calls);
		await dialogs.WaitForElement("[data-testid=confirm-ok]").ClickAsync(new()).ConfigureAwait(true);
		await click.ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains(expected, cut.Find(ALERT).TextContent, StringComparison.Ordinal));
		Assert.Contains("delete:default:mail", LimitClient.Calls);
	}

	[Fact]
	public async Task ACancelledDelete_SendsNothing()
	{
		OneLimit();
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<LimitListView> cut = RenderLimits();
		cut.WaitForElement("[aria-label='Delete mail']");

		// The click ends only when the question it asks is answered
		Task click = cut.Find("[aria-label='Delete mail']").ClickAsync(new());
		await dialogs.WaitForElement("[data-testid=confirm-cancel]").ClickAsync(new()).ConfigureAwait(true);
		await click.ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Empty(dialogs.FindAll("[data-testid=confirm-ok]")));
		Assert.DoesNotContain("delete:default:mail", LimitClient.Calls);
	}

	[Theory]
	[InlineData("list", "get")]
	[InlineData("get", "set")]
	public async Task AReadThatEndsAfterTheListIsGone_ReadsNothingMore(string held, string next)
	{
		OneLimit();
		TaskCompletionSource gate = new();
		LimitClient.Gates[held] = gate.Task;
		IRenderedComponent<LimitListView> cut = RenderLimits();

		await cut.InvokeAsync(() =>
		{
			cut.Instance.Dispose();
			cut.Instance.Dispose();
		}).ConfigureAwait(true);
		await cut.InvokeAsync(gate.SetResult).ConfigureAwait(true);

		Assert.DoesNotContain(LimitClient.Calls, call => call.StartsWith($"{next}:", StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("tbody tr"));
	}

	[Theory]
	[InlineData(HttpStatusCode.NotImplemented, "settings", "This task hub offers no limits")]
	[InlineData(HttpStatusCode.Unauthorized, "settings", "Sign in")]
	[InlineData(HttpStatusCode.InternalServerError, "settings", "Could not read the fairness settings (500).")]
	[InlineData(HttpStatusCode.InternalServerError, "usage", "Could not read what runs under the fairness keys (500).")]
	public void AFailedRead_IsTheStateOfFairness(HttpStatusCode status, string operation, string expected)
	{
		LimitClient.Refusals[operation] = status;

		IRenderedComponent<FairnessView> cut = RenderFairness();

		cut.WaitForAssertion(() => Assert.Contains(expected, cut.Markup, StringComparison.OrdinalIgnoreCase));
		Assert.Empty(cut.FindAll("[data-testid=wf-fairness-save]"));
	}

	[Theory]
	[InlineData(null, "None")]
	[InlineData(7, "7")]
	public void AReader_SeesTheSettingsAndTheCap(int? cap, string expected)
	{
		LimitClient.SettingsResponse = FakeWorkflowApiClient.Ok(new WorkflowFairnessSettingsModel { Enabled = cap is not null, DefaultWeight = 2, DefaultMaxRunning = cap });
		LimitClient.UsageResponse = Usage(new WorkflowFairnessUsageResponse { Key = string.Empty, Weight = 2 });

		IRenderedComponent<FairnessView> cut = RenderFairness(manage: false);

		cut.WaitForAssertion(() => Assert.Contains("(no key)", cut.Markup, StringComparison.Ordinal));
		Assert.Equal([cap is null ? "Off" : "On", "2", expected], cut.FindAll("[data-testid=wf-fairness-settings] dd").Select(static item => item.TextContent));
		Assert.Empty(cut.FindAll("tbody button"));
	}

	[Fact]
	public async Task SavedSettings_CarryWhatWasEntered()
	{
		IRenderedComponent<FairnessView> cut = RenderFairness();
		cut.WaitForElement("[data-testid=wf-fairness-save]");
		await cut.Find("[data-testid=wf-fairness-enabled]").ClickAsync(new()).ConfigureAwait(true);
		await cut.Find("[data-testid=wf-fairness-default-weight]").InputAsync("3").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-fairness-default-cap]").InputAsync("5").ConfigureAwait(true);

		await cut.Find("[data-testid=wf-fairness-save]").ClickAsync(new()).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains("Saved the fairness settings.", cut.Find(ALERT).TextContent, StringComparison.Ordinal));
		WorkflowFairnessSettingsModel saved = Assert.Single(LimitClient.SavedSettings);
		Assert.True(saved.Enabled);
		Assert.Equal(3, saved.DefaultWeight);
		Assert.Equal(5, saved.DefaultMaxRunning);
	}

	[Theory]
	[InlineData("default-weight", "")]
	[InlineData("default-weight", "0")]
	[InlineData("default-cap", "x")]
	public async Task InvalidSettings_AreNotSent(string field, string value)
	{
		IRenderedComponent<FairnessView> cut = RenderFairness();
		cut.WaitForElement("[data-testid=wf-fairness-save]");
		await cut.Find($"[data-testid=wf-fairness-{field}]").InputAsync(value).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-fairness-save]").ClickAsync(new()).ConfigureAwait(true);

		Assert.Contains("The default weight is a whole number", cut.Find(ALERT).TextContent, StringComparison.Ordinal);
		Assert.Empty(LimitClient.SavedSettings);
	}

	[Theory]
	[InlineData(" ", "1", "A fairness key is required.")]
	[InlineData("tenant-a", "0", "Weight and cap are whole numbers of at least 1.")]
	public async Task AnInvalidKey_IsNotSent(string key, string weight, string expected)
	{
		IRenderedComponent<FairnessView> cut = RenderFairness();
		cut.WaitForElement("[data-testid=wf-fairness-key-save]");
		await cut.Find("[data-testid=wf-fairness-key]").InputAsync(key).ConfigureAwait(true);
		await cut.Find("[data-testid=wf-fairness-weight]").InputAsync(weight).ConfigureAwait(true);

		await cut.Find("[data-testid=wf-fairness-key-save]").ClickAsync(new()).ConfigureAwait(true);

		Assert.Contains(expected, cut.Find(ALERT).TextContent, StringComparison.Ordinal);
		Assert.Empty(LimitClient.SavedKeys);
	}

	[Theory]
	[InlineData(null, "Saved key 'tenant-a'.")]
	[InlineData(HttpStatusCode.Conflict, "Could not save the key (409).")]
	public async Task ASavedKey_SaysHowItEnded(HttpStatusCode? refusal, string expected)
	{
		if (refusal is { } status)
		{
			LimitClient.Refusals["setkey"] = status;
		}

		IRenderedComponent<FairnessView> cut = RenderFairness();
		cut.WaitForElement("[data-testid=wf-fairness-key-save]");
		await cut.Find("[data-testid=wf-fairness-key]").InputAsync("tenant-a").ConfigureAwait(true);
		await cut.Find("[data-testid=wf-fairness-cap]").InputAsync("4").ConfigureAwait(true);

		await cut.Find("[data-testid=wf-fairness-key-save]").ClickAsync(new()).ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Contains(expected, cut.Find(ALERT).TextContent, StringComparison.Ordinal));
		WorkflowFairnessKeyModel saved = Assert.Single(LimitClient.SavedKeys);
		Assert.Null(saved.Weight);
		Assert.Equal(4, saved.MaxRunning);
	}

	[Theory]
	[InlineData(1, null, null, null)]
	[InlineData(3, 2, "3", "2")]
	public async Task Change_LeavesWhatEqualsTheDefaultEmpty(int weight, int? cap, string? shownWeight, string? shownCap)
	{
		LimitClient.UsageResponse = Usage(new WorkflowFairnessUsageResponse { Key = "tenant-a", Weight = weight, MaxRunning = cap });
		IRenderedComponent<FairnessView> cut = RenderFairness();
		cut.WaitForElement("[aria-label='Change tenant-a']");

		await cut.Find("[aria-label='Change tenant-a']").ClickAsync(new()).ConfigureAwait(true);

		Assert.Equal("tenant-a", cut.Find("[data-testid=wf-fairness-key]").GetAttribute("value"));
		Assert.Equal(shownWeight ?? string.Empty, cut.Find("[data-testid=wf-fairness-weight]").GetAttribute("value") ?? string.Empty);
		Assert.Equal(shownCap ?? string.Empty, cut.Find("[data-testid=wf-fairness-cap]").GetAttribute("value") ?? string.Empty);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task UseDefaults_AsksFirst(bool confirm)
	{
		LimitClient.UsageResponse = Usage(new WorkflowFairnessUsageResponse { Key = "tenant-a", Weight = 3 });
		IRenderedComponent<OverlayProvider> dialogs = RenderOverlays();
		IRenderedComponent<FairnessView> cut = RenderFairness();
		cut.WaitForElement("[aria-label='Use defaults for tenant-a']");

		// The click ends only when the question it asks is answered
		Task click = cut.Find("[aria-label='Use defaults for tenant-a']").ClickAsync(new());
		IElement answer = dialogs.WaitForElement(confirm ? "[data-testid=confirm-ok]" : "[data-testid=confirm-cancel]");
		await answer.ClickAsync(new()).ConfigureAwait(true);
		await click.ConfigureAwait(true);

		cut.WaitForAssertion(() => Assert.Empty(dialogs.FindAll("[data-testid=confirm-ok]")));
		cut.WaitForAssertion(() => Assert.Equal(confirm, LimitClient.Calls.Contains("deletekey:default:tenant-a")));
	}

	[Theory]
	[InlineData("settings", "usage")]
	[InlineData("usage", "deletekey")]
	public async Task AReadThatEndsAfterFairnessIsGone_ShowsNothing(string held, string next)
	{
		TaskCompletionSource gate = new();
		LimitClient.Gates[held] = gate.Task;
		IRenderedComponent<FairnessView> cut = RenderFairness();

		await cut.InvokeAsync(() =>
		{
			cut.Instance.Dispose();
			cut.Instance.Dispose();
		}).ConfigureAwait(true);
		await cut.InvokeAsync(gate.SetResult).ConfigureAwait(true);

		Assert.DoesNotContain(LimitClient.Calls, call => call.StartsWith($"{next}:", StringComparison.Ordinal));
		Assert.Empty(cut.FindAll("[data-testid=wf-fairness-save]"));
	}

	private static ApiResponse<IReadOnlyList<WorkflowFairnessUsageResponse>> Usage(params WorkflowFairnessUsageResponse[] usage)
		=> FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowFairnessUsageResponse>>(usage);

	private IRenderedComponent<LimitListView> RenderLimits()
		=> Render<LimitListView>(parameters => parameters.Add(view => view.TaskHub, "default").Add(view => view.CanManage, true));

	private IRenderedComponent<FairnessView> RenderFairness(bool manage = true)
		=> Render<FairnessView>(parameters => parameters.Add(view => view.TaskHub, "default").Add(view => view.CanManage, manage));

	private void OneLimit()
		=> LimitClient.ListResponse = FakeWorkflowApiClient.Ok<IReadOnlyList<WorkflowLimitDefinitionModel>>(
			[new() { Name = "mail", MaxConcurrent = 10, RatePermits = 4, RatePeriod = TimeSpan.FromMinutes(1) }]);
}
