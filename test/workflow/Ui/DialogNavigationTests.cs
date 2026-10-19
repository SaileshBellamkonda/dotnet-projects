// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo;

using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers what a change of the address does to the dialogs of the run screens: a change of the query leaves them open,
/// and going to another page cancels them.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DialogNavigationTests : WorkflowUiTestContext
{
	[Theory]
	[InlineData(typeof(RestartDialog))]
	[InlineData(typeof(RerunDialog))]
	public async Task OnlyAnotherPage_CancelsTheDialog(Type dialog)
	{
		IRenderedComponent<OverlayProvider> dialogHost = RenderOverlays();
		IOverlayService overlays = Services.GetRequiredService<IOverlayService>();
		NavigationManager navigation = Services.GetRequiredService<NavigationManager>();
		Task<OverlayResult> answer = null!;
		// A block, so that the call returns once the dialog is open and not once it is answered.
		await dialogHost.InvokeAsync(() =>
		{
			answer = dialog == typeof(RestartDialog)
				? overlays.ShowDialogAsync<RestartDialog>("Restart", new OverlayParameters().Add(nameof(RestartDialog.InstanceId), "i-1"))
				: overlays.ShowDialogAsync<RerunDialog>("Re-run", new OverlayParameters()
					.Add(nameof(RerunDialog.StepTitle), "Reserve")
					.Add(nameof(RerunDialog.Preview), new RerunPreviewResponse { TasksToRun = [], EventsToDeliver = [], LocksToRelease = [], TimersToSet = [] }));
		}).ConfigureAwait(true);
		dialogHost.WaitForElement("[role=dialog]");

		await dialogHost.InvokeAsync(() => navigation.NavigateTo(navigation.Uri + "?step=3")).ConfigureAwait(true);

		Assert.False(answer.IsCompleted);

		await dialogHost.InvokeAsync(() => navigation.NavigateTo("elsewhere")).ConfigureAwait(true);

		Assert.True((await answer.WaitAsync(TimeSpan.FromSeconds(10), Xunit.TestContext.Current.CancellationToken).ConfigureAwait(true)).Cancelled);
	}
}
