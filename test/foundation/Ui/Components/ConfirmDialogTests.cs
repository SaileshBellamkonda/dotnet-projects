// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using AngleSharp.Dom;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// Covers <see cref="ConfirmDialog"/> as a caller sees it: asked through <see cref="IOverlayService"/>, answered in the
/// dialog, and read back from the answer.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConfirmDialogTests : BunitContext
{
	// A dialog renders and answers later than the call, past the default of one second on a loaded machine.
	private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(10);

	[Fact]
	public async Task Confirming_AfterTypingAReason_AnswersWithTheReason()
	{
		IRenderedComponent<OverlayProvider> overlays = Host();
		Task<(bool Confirmed, string Reason)> answer = await AskAsync(overlays, showReasonField: true).ConfigureAwait(true);

		await overlays.Find("[data-testid=confirm-reason]").InputAsync("No longer needed.").ConfigureAwait(true);
		await ClickAsync(overlays, "confirm-ok").ConfigureAwait(true);

		Assert.Equal((true, "No longer needed."), await WaitAsync(answer).ConfigureAwait(true));
	}

	[Fact]
	public async Task Confirming_WithoutAReasonField_AnswersWithAnEmptyReason()
	{
		IRenderedComponent<OverlayProvider> overlays = Host();
		Task<(bool Confirmed, string Reason)> answer = await AskAsync(overlays).ConfigureAwait(true);

		Assert.Empty(overlays.FindAll("textarea, input"));
		await ClickAsync(overlays, "confirm-ok").ConfigureAwait(true);

		Assert.Equal((true, string.Empty), await WaitAsync(answer).ConfigureAwait(true));
	}

	[Fact]
	public async Task TheDialog_ShowsWhatTheCallerGave()
	{
		IRenderedComponent<OverlayProvider> overlays = Host();

		await AskAsync(overlays, confirmText: "Delete", confirmTone: UiTone.Error).ConfigureAwait(true);

		IElement dialog = overlays.Find("[role=dialog]");
		Assert.Equal("Delete the run?", overlays.Find($"#{dialog.GetAttribute("aria-labelledby")}").TextContent);
		Assert.Contains("The history goes with it.", dialog.TextContent, StringComparison.Ordinal);
		Assert.Equal("Delete", overlays.Find("[data-testid=confirm-ok]").TextContent.Trim());
		Assert.Contains("ui-tone-error", overlays.Find("[data-testid=confirm-ok]").ClassList);
		Assert.Equal(["Cancel", "Delete"], dialog.QuerySelectorAll("button").Select(button => button.TextContent.Trim()));
	}

	[Theory]
	[InlineData("button")]
	[InlineData("escape")]
	[InlineData("navigation")]
	public async Task WhatIsNotAConfirmation_AnswersNo(string way)
	{
		IRenderedComponent<OverlayProvider> overlays = Host();
		Task<(bool Confirmed, string Reason)> answer = await AskAsync(overlays, showReasonField: true).ConfigureAwait(true);
		await overlays.Find("[data-testid=confirm-reason]").InputAsync("Half written").ConfigureAwait(true);

		switch (way)
		{
			case "button":
				await ClickAsync(overlays, "confirm-cancel").ConfigureAwait(true);
				break;
			case "escape":
				await overlays.Find("[role=dialog]").KeyDownAsync(new KeyboardEventArgs { Key = "Escape" }).ConfigureAwait(true);
				break;
			default:
				await overlays.InvokeAsync(() => Services.GetRequiredService<NavigationManager>().NavigateTo("elsewhere")).ConfigureAwait(true);
				break;
		}

		Assert.Equal((false, string.Empty), await WaitAsync(answer).ConfigureAwait(true));
		overlays.WaitForAssertion(() => Assert.Empty(overlays.FindAll("[role=dialog]")), _timeout);
	}

	// A page keeps its view in the query and may replace it while it is open, such as when a list is read again.
	[Theory]
	[InlineData("?step=3")]
	[InlineData("#history")]
	public async Task AChangeOfTheAddressThatStaysOnThePage_LeavesTheDialogOpen(string address)
	{
		IRenderedComponent<OverlayProvider> overlays = Host();
		Task<(bool Confirmed, string Reason)> answer = await AskAsync(overlays).ConfigureAwait(true);
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();

		await overlays.InvokeAsync(() => navigation.NavigateTo(navigation.Uri + address)).ConfigureAwait(true);

		Assert.False(answer.IsCompleted);
		await ClickAsync(overlays, "confirm-ok").ConfigureAwait(true);
		Assert.True((await WaitAsync(answer).ConfigureAwait(true)).Confirmed);
	}

	[Fact]
	public async Task RequiredText_EnablesTheConfirmButtonOnlyWhenTypedExactly()
	{
		IRenderedComponent<OverlayProvider> overlays = Host();
		Task<(bool Confirmed, string Reason)> answer = await AskAsync(overlays, requiredText: "orders-hub").ConfigureAwait(true);
		IElement field = overlays.Find("[data-testid=confirm-required-text]");

		Assert.Equal("Type orders-hub to confirm", overlays.Find($"label[for='{field.Id}']").TextContent);
		Assert.True(overlays.Find("[data-testid=confirm-ok]").HasAttribute("disabled"));

		await overlays.Find("[data-testid=confirm-required-text]").InputAsync("Orders-Hub").ConfigureAwait(true);
		Assert.True(overlays.Find("[data-testid=confirm-ok]").HasAttribute("disabled"));

		await overlays.Find("[data-testid=confirm-required-text]").InputAsync("orders-hub").ConfigureAwait(true);
		Assert.False(overlays.Find("[data-testid=confirm-ok]").HasAttribute("disabled"));
		await ClickAsync(overlays, "confirm-ok").ConfigureAwait(true);

		Assert.True((await WaitAsync(answer).ConfigureAwait(true)).Confirmed);
	}

	private static Task ClickAsync(IRenderedComponent<OverlayProvider> overlays, string testId)
		=> overlays.Find($"[data-testid={testId}]").ClickAsync(new MouseEventArgs());

	private static Task<(bool Confirmed, string Reason)> WaitAsync(Task<(bool Confirmed, string Reason)> answer)
		=> answer.WaitAsync(_timeout, Xunit.TestContext.Current.CancellationToken);

	private IRenderedComponent<OverlayProvider> Host() => this.AddLumeoForTests().Overlays;

	// Asks on the renderer's own synchronization context, and returns once the dialog is there.
	private async Task<Task<(bool Confirmed, string Reason)>> AskAsync(IRenderedComponent<OverlayProvider> overlays, string confirmText = "Confirm",
		UiTone confirmTone = UiTone.Primary, bool showReasonField = false, string? requiredText = null)
	{
		IOverlayService service = Services.GetRequiredService<IOverlayService>();
		Task<(bool Confirmed, string Reason)>? answer = null;

		await overlays.InvokeAsync(() =>
		{
			answer = ConfirmDialog.AskAsync(service, "Delete the run?", "The history goes with it.", confirmText, confirmTone, showReasonField, requiredText,
				Xunit.TestContext.Current.CancellationToken);
		}).ConfigureAwait(true);
		overlays.WaitForAssertion(() => overlays.Find("[data-testid=confirm-ok]"), _timeout);

		return answer!;
	}
}
