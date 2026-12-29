// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Utils.Destinations;

/// <summary>Decides whether a named destination, such as a queue, a topic or a bucket, is on a list of allowed names.</summary>
/// <remarks>
/// <para>
/// An entry allows the destination with exactly that name. An entry that ends in <c>*</c> allows every destination that
/// starts with the text before that <c>*</c>, so the entry <c>*</c> allows every destination. A <c>*</c> anywhere else is an
/// ordinary character, and there is no other wildcard.
/// </para>
/// <para>
/// Names are compared ordinally: case matters, and no culture or Unicode normalization applies. An empty list allows
/// nothing. An instance does not change after it is created and is safe to use from several threads.
/// </para>
/// </remarks>
public sealed class DestinationAllowList
{
	private const char WILDCARD = '*';

	private readonly string[] _entries;

	/// <summary>Initializes a new instance of the <see cref="DestinationAllowList"/> class.</summary>
	/// <param name="entries">The allowed names and prefixes. The list is copied.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="entries"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an entry is <see langword="null"/>.</exception>
	public DestinationAllowList(IEnumerable<string> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		_entries = [.. entries];
		if (Array.Exists(_entries, static entry => entry is null))
		{
			throw new ArgumentException("An entry of the list is null.", nameof(entries));
		}
	}

	/// <summary>Determines whether a destination is allowed.</summary>
	/// <param name="destination">The name of the destination.</param>
	/// <returns><see langword="true"/> when an entry allows the destination; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="destination"/> is <see langword="null"/>.</exception>
	public bool IsAllowed(string destination)
	{
		ArgumentNullException.ThrowIfNull(destination);

		foreach (string entry in _entries)
		{
			bool matches = entry.EndsWith(WILDCARD)
				? destination.AsSpan().StartsWith(entry.AsSpan(0, entry.Length - 1), StringComparison.Ordinal)
				: string.Equals(destination, entry, StringComparison.Ordinal);
			if (matches)
			{
				return true;
			}
		}

		return false;
	}
}
