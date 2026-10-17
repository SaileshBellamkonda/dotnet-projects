// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo;
using Lumeo.Services;

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// Proves the setup of <see cref="LumeoTestExtensions"/>: what the overlay and toast services show can be read back.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LumeoTestExtensionsTests : BunitContext
{
	// Dialogs and toasts render later than their service call, past the default of one second on a loaded machine.
	private static readonly TimeSpan _renderTimeout = TimeSpan.FromSeconds(10);

	[Fact]
	public void ADialog_OpenedThroughTheOverlayService_ShowsItsTitleAndBody()
	{
		(IRenderedComponent<OverlayProvider> overlays, _) = this.AddLumeoForTests();

		_ = Services.GetRequiredService<IOverlayService>().ShowDialogAsync<DialogBody>("Delete the run?");

		overlays.WaitForAssertion(() =>
		{
			string dialog = overlays.Find("[role='dialog']").TextContent;

			Assert.Contains("Delete the run?", dialog, StringComparison.Ordinal);
			Assert.Contains("The history goes with it.", dialog, StringComparison.Ordinal);
		}, _renderTimeout);
	}

	[Fact]
	public void ASuccessToast_ShowsItsMessage()
	{
		(_, IRenderedComponent<ToastProvider> toasts) = this.AddLumeoForTests();

		Services.GetRequiredService<IToastService>().Success("The run was deleted.");

		toasts.WaitForAssertion(() => Assert.Contains("The run was deleted.", toasts.Markup, StringComparison.Ordinal), _renderTimeout);
	}

	// The body of a dialog is a component that the service renders by its type.
	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The overlay provider creates it from the type.")]
	private sealed class DialogBody : ComponentBase
	{
		protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "The history goes with it.");
	}
}
