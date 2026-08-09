// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Components;

namespace GoldBull.Ui.Components;

/// <summary>
/// One tab of <see cref="UrlTabs"/>.
/// </summary>
public sealed record UrlTab
{
	/// <summary>
	/// Describes a tab.
	/// </summary>
	/// <param name="id">The name of the tab in the address; unique within its set.</param>
	/// <param name="title">The label of the tab.</param>
	/// <param name="content">What the tab shows. It is rendered only while the tab is open.</param>
	/// <exception cref="ArgumentNullException"><paramref name="id"/>, <paramref name="title"/> or <paramref name="content"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="title"/> is empty or white space.</exception>
	public UrlTab(string id, string title, RenderFragment content)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentException.ThrowIfNullOrWhiteSpace(title);
		ArgumentNullException.ThrowIfNull(content);

		Id = id;
		Title = title;
		Content = content;
	}

	/// <summary>
	/// Gets the name of the tab in the address.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string Id { get; }

	/// <summary>
	/// Gets the label of the tab.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string Title { get; }

	/// <summary>
	/// Gets what the tab shows.
	/// </summary>
	/// <value>The markup of the panel.</value>
	public RenderFragment Content { get; }

	/// <summary>
	/// Gets the icon shown beside the label.
	/// </summary>
	/// <value>
	/// A key of <see cref="UiIcons"/>, SVG markup that is one <c>svg</c> element, or <see langword="null"/> for none; any
	/// other text draws no icon.
	/// </value>
	/// <remarks>
	/// <para>SVG markup is rendered unescaped. It must never come from user or server data.</para>
	/// </remarks>
	public string? Icon { get; init; }
}
