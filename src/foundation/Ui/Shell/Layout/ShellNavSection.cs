// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Layout;

/// <summary>
/// One block of the navigation: the entries of a group, or those outside any group.
/// </summary>
/// <param name="Title">The heading of the group, or <see langword="null"/> for the entries outside any group.</param>
/// <param name="Items">The entries in the order shown.</param>
internal sealed record ShellNavSection(string? Title, IReadOnlyList<UiNavItem> Items)
{
	/// <summary>
	/// Arranges entries: those outside any group first, then each group by its order and title; within a block by order
	/// and title.
	/// </summary>
	/// <param name="modules">The registered modules, which declare the groups.</param>
	/// <param name="items">The entries to show.</param>
	/// <returns>The blocks that have entries.</returns>
	/// <remarks>
	/// Modules that declare a group with the same identifier share it, and the first declaration names and places it. An
	/// entry that names a group nobody declares is listed outside any group.
	/// </remarks>
	public static List<ShellNavSection> Build(IEnumerable<UiModule> modules, IEnumerable<UiNavItem> items)
	{
		ArgumentNullException.ThrowIfNull(modules);
		ArgumentNullException.ThrowIfNull(items);

		Dictionary<string, UiNavGroup> groups = new(StringComparer.Ordinal);

		foreach (UiNavGroup group in modules.SelectMany(static module => module.NavGroups))
		{
			groups.TryAdd(group.Id, group);
		}

		ILookup<string?, UiNavItem> byGroup = items.ToLookup(item => item.GroupId is not null && groups.ContainsKey(item.GroupId) ? item.GroupId : null);
		List<ShellNavSection> sections = [];

		if (byGroup[null].Any())
		{
			sections.Add(new(null, Sorted(byGroup[null])));
		}

		sections.AddRange(groups.Values
			.Where(group => byGroup[group.Id].Any())
			.OrderBy(static group => group.Order)
			.ThenBy(static group => group.Title, StringComparer.OrdinalIgnoreCase)
			.Select(group => new ShellNavSection(group.Title, Sorted(byGroup[group.Id]))));

		return sections;
	}

	private static List<UiNavItem> Sorted(IEnumerable<UiNavItem> items)
		=> [.. items.OrderBy(static item => item.Order).ThenBy(static item => item.Title, StringComparer.OrdinalIgnoreCase)];
}
