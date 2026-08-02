// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Json.Logic.Internal;

/// <summary>
/// A bounded cache of linear-time regular expressions, owned by one engine.
/// </summary>
/// <remarks>
/// The cache is emptied when it is full: rules reuse a handful of patterns, so a full cache means the patterns are changing and the
/// old ones are not worth keeping. It never holds more than <see cref="CAPACITY"/> expressions, however many threads add to it.
/// </remarks>
internal sealed class RegexCache
{
	/// <summary>The most regular expressions the cache keeps.</summary>
	internal const int CAPACITY = 256;

	private readonly ConcurrentDictionary<(string Pattern, RegexOptions Options), Regex> _entries = new();

	private readonly Lock _gate = new();

	/// <summary>Gets the number of regular expressions in the cache.</summary>
	/// <value>The number of cached expressions.</value>
	internal int Count => _entries.Count;

	/// <summary>
	/// Looks for a cached linear-time regular expression without building one.
	/// </summary>
	/// <param name="pattern">The regular-expression pattern.</param>
	/// <param name="options">A comma-separated list of option names, or <see langword="null"/> for the default.</param>
	/// <param name="regex">The cached expression, or <see langword="null"/> when there is none.</param>
	/// <returns><see langword="true"/> when the expression is cached.</returns>
	internal bool TryGet(string pattern, string? options, [NotNullWhen(true)] out Regex? regex)
		=> _entries.TryGetValue((pattern, LogicRegex.LinearOptions(options)), out regex);

	/// <summary>
	/// Gets a linear-time regular expression, building and caching it on first use.
	/// </summary>
	/// <param name="pattern">The regular-expression pattern.</param>
	/// <param name="options">A comma-separated list of option names, or <see langword="null"/> for the default.</param>
	/// <returns>The cached or newly built expression.</returns>
	/// <exception cref="JsonLogicException">The pattern is empty, invalid, or uses a construct the linear-time engine does not support.</exception>
	internal Regex Get(string? pattern, string? options)
	{
		RegexOptions resolved = LogicRegex.LinearOptions(options);
		if (!string.IsNullOrEmpty(pattern) && _entries.TryGetValue((pattern, resolved), out Regex? cached))
		{
			return cached;
		}

		Regex created = LogicRegex.Build(pattern, resolved);

		// Looking is lock-free; only the change of the contents is serialised, so that threads that miss at the same time cannot all
		// find room for one more and take the cache over its capacity.
		lock (_gate)
		{
			if (_entries.Count >= CAPACITY)
			{
				_entries.Clear();
			}

			_entries[(pattern!, resolved)] = created;
		}

		return created;
	}
}
