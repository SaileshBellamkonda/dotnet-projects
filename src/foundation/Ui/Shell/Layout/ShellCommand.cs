// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ui.Shell.Layout;

/// <summary>
/// One entry of the command palette: a navigation entry or a command of a module, with what it takes to be offered it.
/// </summary>
/// <param name="ModuleId">The module it comes from, whose permission provider answers for it.</param>
/// <param name="Title">What it is called.</param>
/// <param name="Category">The heading it is known under, or <see langword="null"/>.</param>
/// <param name="Icon">The icon beside it, or <see langword="null"/>.</param>
/// <param name="Href">Where it leads, relative to the application base.</param>
/// <param name="Keywords">Further words that find it.</param>
/// <param name="RequiredPermissions">The permissions it takes, all of them.</param>
internal sealed record ShellCommand(
	string ModuleId,
	string Title,
	string? Category,
	string? Icon,
	string Href,
	IReadOnlyList<string> Keywords,
	IReadOnlyList<string> RequiredPermissions)
{
	/// <summary>
	/// Lists what the modules offer: their navigation entries, in the order and under the headings of the menu, and after
	/// them their commands, in the order of the modules.
	/// </summary>
	/// <param name="modules">The registered modules.</param>
	/// <returns>The entries, whatever the user may do.</returns>
	public static List<ShellCommand> From(IEnumerable<UiModule> modules)
	{
		ArgumentNullException.ThrowIfNull(modules);

		UiModule[] registered = [.. modules];
		Dictionary<UiNavItem, string> owners = new(ReferenceEqualityComparer.Instance);

		foreach (UiModule module in registered)
		{
			foreach (UiNavItem item in module.NavItems)
			{
				owners.TryAdd(item, module.Id);
			}
		}

		List<ShellNavSection> sections = ShellNavSection.Build(registered, registered.SelectMany(static module => module.NavItems));

		return
		[
			.. sections.SelectMany(section => section.Items.Select(item => new ShellCommand(
				owners[item],
				item.Title,
				section.Title,
				item.Icon,
				item.Href,
				[],
				item.RequiredPermission is { } permission ? [permission] : []))),
			.. registered.SelectMany(static module => module.Commands.Select(command => new ShellCommand(
				module.Id,
				command.Title,
				command.Category,
				command.Icon,
				command.Href,
				command.Keywords,
				command.RequiredPermissions))),
		];
	}

	/// <summary>
	/// Gets whether every word of a text is somewhere in the title, the heading or the keywords, whatever the case.
	/// </summary>
	/// <param name="text">What the user typed; blank matches everything.</param>
	/// <returns><see langword="true"/> when the entry is one the user looks for.</returns>
	public bool Matches(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
			.All(word => Holds(Title, word) || Holds(Category, word) || Keywords.Any(keyword => Holds(keyword, word)));
	}

	private static bool Holds(string? value, string word) => value?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
}
