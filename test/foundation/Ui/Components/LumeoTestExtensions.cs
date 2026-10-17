// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Lumeo;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ui.Components;

/// <summary>
/// Gives a bUnit context what Lumeo components need from a host. This file needs only bUnit and Lumeo, so that another
/// test project can link it.
/// </summary>
internal static class LumeoTestExtensions
{
	/// <summary>
	/// Registers the Lumeo services, lets every script call return a default, and renders the two providers that show
	/// dialogs and toasts. Rendering closes the service collection of the context, so register everything else first.
	/// </summary>
	/// <param name="context">The test context.</param>
	/// <returns>The rendered providers, in whose markup a dialog or a toast appears.</returns>
	public static (IRenderedComponent<OverlayProvider> Overlays, IRenderedComponent<ToastProvider> Toasts) AddLumeoForTests(this BunitContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		context.Services.AddLumeo();
		context.JSInterop.Mode = JSRuntimeMode.Loose;

		return (context.Render<OverlayProvider>(), context.Render<ToastProvider>());
	}
}
