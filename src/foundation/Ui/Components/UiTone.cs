// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// What a component says with its colour.
/// </summary>
public enum UiTone
{
	/// <summary>No meaning of its own; the colour of the surrounding text.</summary>
	Default,

	/// <summary>The main thing, such as the action a screen is for.</summary>
	Primary,

	/// <summary>Something beside the main thing.</summary>
	Secondary,

	/// <summary>Worth knowing.</summary>
	Info,

	/// <summary>It worked, or it is well.</summary>
	Success,

	/// <summary>It needs attention.</summary>
	Warning,

	/// <summary>It failed, or it cannot be taken back.</summary>
	Error,
}
