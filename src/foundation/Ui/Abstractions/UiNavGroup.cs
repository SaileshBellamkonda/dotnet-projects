// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui;

/// <summary>
/// A heading in the navigation of a shell under which related entries are listed.
/// </summary>
/// <remarks>
/// <para>
/// Modules that declare a group with the same <see cref="Id"/> share it, which lets a host's own pages sit beside the
/// pages of a library. Entries join a group through <see cref="UiNavItem.GroupId"/>.
/// </para>
/// </remarks>
public sealed record UiNavGroup
{
	/// <summary>
	/// Describes a navigation group.
	/// </summary>
	/// <param name="id">The identifier that entries use to join the group, compared ordinally.</param>
	/// <param name="title">The text shown as the heading of the group.</param>
	/// <param name="order">The position of the group among the groups; lower values come first.</param>
	/// <exception cref="ArgumentNullException"><paramref name="id"/> or <paramref name="title"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="id"/> or <paramref name="title"/> is empty or white space.</exception>
	public UiNavGroup(string id, string title, int order = 0)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(id);
		ArgumentException.ThrowIfNullOrWhiteSpace(title);

		Id = id;
		Title = title;
		Order = order;
	}

	/// <summary>
	/// Gets the identifier of the group.
	/// </summary>
	/// <value>A non-empty <see langword="string"/>.</value>
	public string Id { get; }

	/// <summary>
	/// Gets the heading of the group.
	/// </summary>
	/// <value>A non-empty <see langword="string"/> shown to the user.</value>
	public string Title { get; }

	/// <summary>
	/// Gets the position of the group among the groups.
	/// </summary>
	/// <value>Lower values come first; groups with the same value are ordered by title.</value>
	public int Order { get; }
}
