// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace GoldBull.Ui.Shell.Layout;

/// <summary>
/// Placed inside the command list of Lumeo, it chooses the first entry whenever there are entries and none is chosen, so
/// that Enter runs it. It draws nothing.
/// </summary>
/// <remarks>
/// <para>
/// Lumeo chooses an entry only as the text changes, among the entries there are at that moment: not when the palette
/// opens, and not when a text finds something after one that found nothing. What it offers for this is the key that moves
/// the choice, which from no choice goes to the first entry.
/// </para>
/// </remarks>
internal sealed class ShellPaletteChoice : ComponentBase
{
	// So that a list which does not take the key is not asked again and again.
	private bool _asked;

	[CascadingParameter]
	private Lumeo.Command.CommandContext? Context { get; set; }

	/// <inheritdoc/>
	protected override Task OnAfterRenderAsync(bool firstRender)
	{
		if (Context is not { HighlightedItemId: null, VisibleItemCount: > 0 })
		{
			_asked = false;
			return Task.CompletedTask;
		}

		if (_asked)
		{
			return Task.CompletedTask;
		}

		_asked = true;

		return Context.OnNavigationKey.InvokeAsync(new KeyboardEventArgs { Key = "ArrowDown" });
	}
}
