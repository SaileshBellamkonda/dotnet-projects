// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Components;

/// <summary>
/// Says how each <see cref="UiTone"/> looks on the Lumeo components of the kit, in one place.
/// </summary>
/// <remarks>
/// <para>
/// A component of Lumeo has no variant for every tone. Where one is missing, the nearest variant is taken and
/// <see cref="CssClass"/>, which a component sets as well, gives the colour through the style sheet of the kit.
/// </para>
/// </remarks>
internal static class KitTones
{
	/// <summary>
	/// Gets the button variant of a tone.
	/// </summary>
	/// <param name="tone">The tone.</param>
	/// <returns>The variant; there is none for information, success and warning, which take the default one.</returns>
	public static Button.ButtonVariant ButtonVariant(UiTone tone) => tone switch
	{
		UiTone.Default => Button.ButtonVariant.Outline,
		UiTone.Secondary => Button.ButtonVariant.Secondary,
		UiTone.Error => Button.ButtonVariant.Destructive,
		_ => Button.ButtonVariant.Default,
	};

	/// <summary>
	/// Gets the alert variant of a tone.
	/// </summary>
	/// <param name="tone">The tone.</param>
	/// <returns>The variant; the primary tone reads as information, and there is none for the secondary one.</returns>
	public static Alert.AlertVariant AlertVariant(UiTone tone) => tone switch
	{
		UiTone.Primary or UiTone.Info => Alert.AlertVariant.Info,
		UiTone.Success => Alert.AlertVariant.Success,
		UiTone.Warning => Alert.AlertVariant.Warning,
		UiTone.Error => Alert.AlertVariant.Destructive,
		_ => Alert.AlertVariant.Default,
	};

	/// <summary>
	/// Gets the badge variant of a tone.
	/// </summary>
	/// <param name="tone">The tone.</param>
	/// <returns>The variant; there is none for information, which takes the default one.</returns>
	public static Badge.BadgeVariant BadgeVariant(UiTone tone) => tone switch
	{
		UiTone.Default => Badge.BadgeVariant.Outline,
		UiTone.Secondary => Badge.BadgeVariant.Secondary,
		UiTone.Success => Badge.BadgeVariant.Success,
		UiTone.Warning => Badge.BadgeVariant.Warning,
		UiTone.Error => Badge.BadgeVariant.Destructive,
		_ => Badge.BadgeVariant.Default,
	};

	/// <summary>
	/// Gets the class of the kit's style sheet that carries the colour of a tone.
	/// </summary>
	/// <param name="tone">The tone.</param>
	/// <returns>The class name.</returns>
	public static string CssClass(UiTone tone) => tone switch
	{
		UiTone.Primary => "ui-tone-primary",
		UiTone.Secondary => "ui-tone-secondary",
		UiTone.Info => "ui-tone-info",
		UiTone.Success => "ui-tone-success",
		UiTone.Warning => "ui-tone-warning",
		UiTone.Error => "ui-tone-error",
		_ => "ui-tone-default",
	};
}
