// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;

using GoldBull.TextExtract.Reading;

namespace GoldBull.TextExtract;

/// <summary>
/// An ordered list of entries that map a platform pattern and a command pattern to template names.
/// </summary>
/// <remarks>
/// <para>
/// A catalog is read from a small text file in the same lexical family as templates, with a full stop also a word
/// character: the header <c>catalog 1</c> and one <c>entry</c> line per entry, for example
/// <c>entry `cisco_ios` `show version` uses cisco_ios_show_version</c>. Entries are tried in file order and the first
/// entry that matches wins. The catalog is immutable and safe for concurrent use.
/// </para>
/// </remarks>
/// <seealso cref="CatalogEntry"/>
/// <seealso cref="CatalogOptions"/>
/// <seealso cref="TemplateLibrary"/>
public sealed class TemplateCatalog
{
	private readonly CatalogEntry[] _entryArray;
	private readonly ReadOnlyCollection<CatalogEntry> _entries;

	/// <summary>
	/// Initializes a catalog from the entries of a successful read.
	/// </summary>
	/// <param name="entries">The entries in file order; the catalog takes ownership of the array.</param>
	internal TemplateCatalog(CatalogEntry[] entries)
	{
		_entryArray = entries;
		_entries = Array.AsReadOnly(entries);
	}

	/// <summary>
	/// Gets the entries of the catalog.
	/// </summary>
	/// <value>A read-only list in file order.</value>
	public IReadOnlyList<CatalogEntry> Entries => _entries;

	/// <summary>
	/// Reads a catalog from text.
	/// </summary>
	/// <param name="source">The catalog text; the empty text is a catalog without a header.</param>
	/// <param name="options">The limits and the match timeout; <see langword="null"/> means <see cref="CatalogOptions.Default"/>.</param>
	/// <returns>
	/// A result that holds the catalog when no error diagnostic was found, and in every case all diagnostics sorted by
	/// line, then column, then code.
	/// </returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="source"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// Thrown, naming the property, when a limit of <paramref name="options"/> is zero or negative or its match timeout is
	/// outside the valid range.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method never throws for problems of the catalog: it reports them as diagnostics. A leading byte-order mark is
	/// ignored, but it counts toward the size limit. An entry with any problem is dropped, and a catalog with any error
	/// diagnostic is rejected as a whole.
	/// </para>
	/// </remarks>
	public static CatalogParseResult Parse(string source, CatalogOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(source);

		CatalogOptions effective = options ?? CatalogOptions.Default;
		effective.Validate();

		return CatalogReader.Read(source, effective);
	}

	/// <summary>
	/// Tries the entries in file order and returns the first one that matches: its platform pattern has to match the whole
	/// platform text and its command pattern is anchored at the start of the command text.
	/// </summary>
	/// <param name="platform">The platform text, matched as a whole against the platform pattern of each entry.</param>
	/// <param name="command">The command text, matched from its first character against the command pattern of each entry.</param>
	/// <returns>The first matching entry; <see langword="null"/> when no entry of the catalog matches, which is not an error.</returns>
	/// <exception cref="ArgumentNullException">
	/// Thrown for a <see langword="null"/> <paramref name="platform"/> or <paramref name="command"/>; an empty text is an
	/// ordinary argument and simply may not match.
	/// </exception>
	/// <exception cref="RegexMatchTimeoutException">
	/// Thrown when a match exceeds the match timeout of the catalog options; the search ends at that entry and the entries
	/// seen so far are not returned.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The method takes no cancellation token: its work is bounded by the number of entries (the catalog never holds more
	/// than the entry limit), each bounded by the match timeout. Matching is case-sensitive and neither text is trimmed.
	/// </para>
	/// </remarks>
	public CatalogEntry? Find(string platform, string command)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);

		foreach (CatalogEntry entry in _entryArray)
		{
			if (entry.IsMatch(platform, command))
			{
				return entry;
			}
		}

		return null;
	}
}
