// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// One link that a module puts into the navigation of a shell.
/// </summary>
/// <remarks>
/// <para>
/// A shell orders entries by the order of their group, then by <see cref="Order"/>, then by <see cref="Title"/>. An
/// entry that names a <see cref="RequiredPermission"/> is shown only when the permission provider of its module grants
/// it; without such a provider the entry stays hidden.
/// </para>
/// </remarks>
public sealed record UiNavItem
{
	/// <summary>
	/// Describes a navigation entry.
	/// </summary>
	/// <param name="title">The text of the link.</param>
	/// <param name="href">The target, relative to the application base; an empty value is the home page.</param>
	/// <exception cref="ArgumentNullException"><paramref name="title"/> or <paramref name="href"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="title"/> is empty or white space.</exception>
	public UiNavItem(string title, string href)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		ArgumentNullException.ThrowIfNull(href);

		Title = title;
		Href = href;
	}

	/// <summary>
	/// Gets the text of the link.
	/// </summary>
	/// <value>A non-empty <see langword="string"/> shown to the user.</value>
	public string Title { get; }

	/// <summary>
	/// Gets the target of the link.
	/// </summary>
	/// <value>A reference relative to the application base, such as <c>reports</c>; empty for the home page.</value>
	public string Href { get; }

	/// <summary>
	/// Gets whether the entry is the current one only at its own address.
	/// </summary>
	/// <value><see langword="false"/> by default: the addresses below <see cref="Href"/> make it current too.</value>
	/// <remarks>
	/// Set it for an entry whose address is the start of other entries' addresses, such as the home page of a module.
	/// </remarks>
	public bool MatchExact { get; init; }

	/// <summary>
	/// Gets the icon shown beside the title.
	/// </summary>
	/// <value>
	/// A key of the component kit's icons (<c>UiIcons</c>), SVG markup that is one well-formed <c>svg</c> element, or
	/// <see langword="null"/> for none; any other text draws no icon.
	/// </value>
	/// <remarks>
	/// <para>
	/// SVG markup is rendered unescaped, scripts and event handlers included. Write it in the module's own code; it must
	/// never come from user or server data.
	/// </para>
	/// </remarks>
	public string? Icon { get; init; }

	/// <summary>
	/// Gets the identifier of the group the entry belongs to.
	/// </summary>
	/// <value>The <see cref="UiNavGroup.Id"/> of a declared group, or <see langword="null"/> for an entry outside any group.</value>
	public string? GroupId { get; init; }

	/// <summary>
	/// Gets the position of the entry within its group.
	/// </summary>
	/// <value>Lower values come first; zero by default.</value>
	public int Order { get; init; }

	/// <summary>
	/// Gets the permission the current user needs for the entry to be shown.
	/// </summary>
	/// <value>A name the permission provider of the module understands, or <see langword="null"/> when everyone sees the entry.</value>
	/// <remarks>
	/// This hides a link only. The page behind it, and the API it calls, have to check the permission themselves.
	/// </remarks>
	public string? RequiredPermission { get; init; }
}
