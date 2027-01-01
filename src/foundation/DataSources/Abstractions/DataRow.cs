// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DataSources;

/// <summary>One row of a result, with an optional link to the screen that shows it.</summary>
public sealed class DataRow
{
	/// <summary>Initializes a new instance of the <see cref="DataRow"/> class.</summary>
	/// <param name="values">The cells, one per column of the result.</param>
	/// <param name="link">A link relative to the application's base address, such as <c>workflows/abc</c>, or <see langword="null"/> for none.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="values"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="link"/> is not relative to the application.</exception>
	public DataRow(IReadOnlyList<DataValue> values, string? link = null)
	{
		ArgumentNullException.ThrowIfNull(values);

		if (link is not null && !IsApplicationRelative(link))
		{
			throw new ArgumentException("A row link is relative to the application's base address.", nameof(link));
		}

		Values = values;
		Link = link;
	}

	/// <summary>Gets the cells.</summary>
	/// <value>One per column.</value>
	public IReadOnlyList<DataValue> Values { get; }

	/// <summary>Gets the link of the row.</summary>
	/// <value>A relative address, or <see langword="null"/>.</value>
	public string? Link { get; }

	// A browser drops control characters and outer spaces and reads a backslash as a slash before it resolves an address,
	// so all of them are refused. A colon ahead of the first '/', '?' or '#' names a scheme; a leading slash leaves the
	// path base, and two of them name another host.
	private static bool IsApplicationRelative(string link)
	{
		if (link.Length == 0 || link[0] is '/' or ' ' || link[^1] == ' ' || link.Contains('\\', StringComparison.Ordinal) || link.Any(char.IsControl))
		{
			return false;
		}

		int colon = link.IndexOf(':', StringComparison.Ordinal);
		int end = link.AsSpan().IndexOfAny('/', '?', '#');

		return colon < 0 || (end >= 0 && end < colon);
	}
}
