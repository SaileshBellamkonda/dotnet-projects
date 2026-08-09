// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Theme;

/// <summary>
/// What a user can choose about the look of the application, and what applies without a choice.
/// </summary>
/// <remarks>
/// <para>
/// A host restricts a choice by replacing its list; a list with one entry takes the control out of the appearance panel.
/// <see cref="Default"/> has to be among what is offered, so a host that removes the default value names another one. An
/// empty list or a default outside its list throws an <see cref="InvalidOperationException"/> when the options of the
/// shell are first used.
/// </para>
/// <para>
/// A scheme of a host's own is a style sheet with <c>[data-theme="name"]</c> and <c>[data-theme="name"].dark</c> rules
/// that set the variables of Lumeo. A module of the host lists it in its style sheets, and its name goes into
/// <see cref="Schemes"/>.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// builder.Services.AddUiShell(o =>
/// {
///     o.Appearance.Schemes = ["goldbull", "blue"];
///     o.Appearance.Radii = [0.5m];
///     o.Appearance.Default = o.Appearance.Default with { Mode = ShellColorMode.Dark };
/// });
/// </code>
/// </example>
public sealed class ShellAppearanceOptions
{
	// The schemes whose style sheets Lumeo ships; "zinc" is also what the style sheet of Lumeo itself holds.
	internal static readonly IReadOnlyList<string> LumeoSchemes = ["zinc", "blue", "green", "rose", "orange", "violet", "amber", "teal"];

	/// <summary>
	/// Gets or sets the colour modes offered.
	/// </summary>
	/// <value>All three by default.</value>
	public IReadOnlyList<ShellColorMode> Modes { get; set; } = [ShellColorMode.System, ShellColorMode.Light, ShellColorMode.Dark];

	/// <summary>
	/// Gets or sets the colour schemes offered, by name.
	/// </summary>
	/// <value><c>goldbull</c>, the scheme of the shell, and the schemes of Lumeo by default.</value>
	public IReadOnlyList<string> Schemes { get; set; } = ["goldbull", .. LumeoSchemes];

	/// <summary>
	/// Gets or sets the styles of Lumeo offered.
	/// </summary>
	/// <value><c>default</c> and <c>new-york</c> by default.</value>
	public IReadOnlyList<string> Styles { get; set; } = ["default", "new-york"];

	/// <summary>
	/// Gets or sets the base colours offered.
	/// </summary>
	/// <value><c>slate</c>, <c>gray</c>, <c>zinc</c>, <c>neutral</c> and <c>stone</c> by default.</value>
	/// <remarks>
	/// A base colour sets the neutrals. It shows with the <c>goldbull</c> and <c>zinc</c> schemes; the other schemes of
	/// Lumeo bring neutrals of their own, which win over it.
	/// </remarks>
	public IReadOnlyList<string> BaseColors { get; set; } = ["slate", "gray", "zinc", "neutral", "stone"];

	/// <summary>
	/// Gets or sets the corner radii offered, in <c>rem</c>.
	/// </summary>
	/// <value>0, 0.3, 0.5, 0.75 and 1 by default.</value>
	public IReadOnlyList<decimal> Radii { get; set; } = [0m, 0.3m, 0.5m, 0.75m, 1m];

	/// <summary>
	/// Gets or sets what applies to a user who has not chosen.
	/// </summary>
	/// <value>The mode of the system, the <c>goldbull</c> scheme, the default style, slate and a radius of 0.5 by default.</value>
	public ShellAppearance Default { get; set; } = new(ShellColorMode.System, "goldbull", "default", "slate", 0.5m);

	/// <summary>
	/// Refuses options that offer nothing, or whose default is not offered.
	/// </summary>
	/// <exception cref="InvalidOperationException">The options cannot be used.</exception>
	internal void Validate()
	{
		if (Default is null)
		{
			throw new InvalidOperationException("The default appearance of the shell is not set.");
		}

		Check(Modes, Default.Mode, nameof(Modes), nameof(ShellAppearance.Mode));
		Check(Schemes, Default.Scheme, nameof(Schemes), nameof(ShellAppearance.Scheme));
		Check(Styles, Default.Style, nameof(Styles), nameof(ShellAppearance.Style));
		Check(BaseColors, Default.BaseColor, nameof(BaseColors), nameof(ShellAppearance.BaseColor));
		Check(Radii, Default.Radius, nameof(Radii), nameof(ShellAppearance.Radius));

		if (Schemes.Concat(Styles).Concat(BaseColors).Any(string.IsNullOrWhiteSpace))
		{
			throw new InvalidOperationException("An appearance of the shell is offered without a name.");
		}

		if (Radii.Any(static radius => radius < 0))
		{
			throw new InvalidOperationException("A radius offered by the shell is below zero.");
		}
	}

	private static void Check<T>(IReadOnlyList<T>? offered, T chosen, string list, string value)
	{
		if (offered is null || offered.Count == 0)
		{
			throw new InvalidOperationException($"The appearance options of the shell offer nothing in {list}.");
		}

		if (!offered.Contains(chosen))
		{
			throw new InvalidOperationException(
				string.Create(CultureInfo.InvariantCulture, $"The default {value} of the shell, '{chosen}', is not one of the offered {list}."));
		}
	}
}
