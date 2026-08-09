// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Theme;

/// <summary>
/// How the application looks to one user: the colour mode, the colour scheme, the style, the base colour and the radius.
/// </summary>
/// <param name="Mode">The colour mode.</param>
/// <param name="Scheme">The name of the colour scheme, which is the value of the <c>data-theme</c> attribute of the page.</param>
/// <param name="Style">The style of Lumeo, <c>default</c> or <c>new-york</c>.</param>
/// <param name="BaseColor">The base colour of the neutrals, such as <c>slate</c>.</param>
/// <param name="Radius">The corner radius, in <c>rem</c>.</param>
/// <remarks>
/// <para>
/// A value that was stored in a browser is not to be trusted. <see cref="Sanitize"/> gives back values of the lists of the
/// host only, and nothing else of an appearance ever reaches a page.
/// </para>
/// </remarks>
public sealed record ShellAppearance(ShellColorMode Mode, string Scheme, string Style, string BaseColor, decimal Radius)
{
	/// <summary>
	/// Replaces every value that the host does not offer by the default one.
	/// </summary>
	/// <param name="options">What the host offers.</param>
	/// <returns>
	/// An appearance whose every value is the entry of a list of <paramref name="options"/>, or the value of its default
	/// appearance: never the object or the text that was passed in.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="options"/> is <see langword="null"/>.</exception>
	public ShellAppearance Sanitize(ShellAppearanceOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);

		return new ShellAppearance(
			options.Modes.Contains(Mode) ? Mode : options.Default.Mode,
			Allowed(options.Schemes, Scheme) ?? options.Default.Scheme,
			Allowed(options.Styles, Style) ?? options.Default.Style,
			Allowed(options.BaseColors, BaseColor) ?? options.Default.BaseColor,
			options.Radii.Contains(Radius) ? options.Radii.First(radius => radius == Radius) : options.Default.Radius);
	}

	// The entry of the list, never the string that was sent.
	private static string? Allowed(IReadOnlyList<string> list, string? sent) => list.FirstOrDefault(entry => string.Equals(entry, sent, StringComparison.Ordinal));
}
