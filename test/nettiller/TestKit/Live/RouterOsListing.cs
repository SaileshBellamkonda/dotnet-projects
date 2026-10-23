// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Live;

/// <summary>
/// Reads the terse listings of RouterOS (<c>/interface print terse without-paging</c>): one item per line, an item number, the flags and then <c>key=value</c> pairs. The rows of the live tier read the state of
/// an interface from the flags themselves, with no help from a NetTiller profile, so that the tier checks what the router says and not what NetTiller concludes.
/// </summary>
internal static partial class RouterOsListing
{
	/// <summary>Finds the flags of one item of a terse listing.</summary>
	/// <param name="listing">The output of a terse <c>print</c>.</param>
	/// <param name="name">The value of the <c>name</c> key of the item.</param>
	/// <returns>The flags between the item number and the first key, without blanks (<c>R</c> for a running item, <c>X</c> for a disabled one, empty for an item with none); <see langword="null"/> when no item has the name.</returns>
	public static string? FlagsOf(string listing, string name)
	{
		ArgumentNullException.ThrowIfNull(listing);
		ArgumentException.ThrowIfNullOrWhiteSpace(name);

		foreach (string line in Items(listing))
		{
			Match item = ItemLine().Match(line);
			if (item.Success && string.Equals(NameOf(line), name, StringComparison.Ordinal))
			{
				return item.Groups["flags"].Value.Replace(" ", string.Empty, StringComparison.Ordinal);
			}
		}

		return null;
	}

	/// <summary>Splits a terse listing into its item lines.</summary>
	/// <param name="listing">The output of a terse <c>print</c>.</param>
	/// <returns>The lines that start with an item number, in order; none for an empty listing.</returns>
	public static IEnumerable<string> Items(string listing)
	{
		ArgumentNullException.ThrowIfNull(listing);

		return listing
			.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Where(static line => ItemLine().IsMatch(line));
	}

	/// <summary>Reads the <c>name</c> key of an item line.</summary>
	/// <param name="item">An item line.</param>
	/// <returns>The name, or <see langword="null"/> when the line has none.</returns>
	public static string? NameOf(string item)
	{
		ArgumentNullException.ThrowIfNull(item);

		Match name = NameKey().Match(item);
		return name.Success ? name.Groups["name"].Value : null;
	}

	[GeneratedRegex(@"^(?<number>\d+)\s+(?<flags>[A-Za-z ]*?)\s*(?=\S+=)", RegexOptions.CultureInvariant)]
	private static partial Regex ItemLine();

	[GeneratedRegex(@"(?:^|\s)name=(?<name>\S+)", RegexOptions.CultureInvariant)]
	private static partial Regex NameKey();
}
