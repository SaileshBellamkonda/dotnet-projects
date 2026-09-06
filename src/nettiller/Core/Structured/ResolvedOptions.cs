// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Structured;

/// <summary>
/// The validated, pre-parsed form of <see cref="StructuredDiffOptions"/> that one call works with. It is created per call and used by one thread, which lets it keep scratch lists.
/// </summary>
internal sealed class ResolvedOptions
{
	private readonly List<string> _firstTokens = [];
	private readonly List<string> _secondTokens = [];

	private ResolvedOptions(HashSet<string> excludeKeys, PointerGlob[] excludeGlobs, KeyEntry[] keyEntries, StructuredListMode listMode, int maxDepth, int maxChanges)
	{
		ExcludeKeys = excludeKeys;
		ExcludeGlobs = excludeGlobs;
		KeyEntries = keyEntries;
		ListMode = listMode;
		MaxDepth = maxDepth;
		MaxChanges = maxChanges;
	}

	/// <summary>Gets the member names to leave out.</summary>
	public HashSet<string> ExcludeKeys { get; }

	/// <summary>Gets the globs of the members to leave out.</summary>
	public PointerGlob[] ExcludeGlobs { get; }

	/// <summary>Gets the key entries, the entry that wins when several match first.</summary>
	public KeyEntry[] KeyEntries { get; }

	/// <summary>Gets how lists without a key entry are treated.</summary>
	public StructuredListMode ListMode { get; }

	/// <summary>Gets the depth from which a subtree is compared as one unit.</summary>
	public int MaxDepth { get; }

	/// <summary>Gets the largest number of changes to report.</summary>
	public int MaxChanges { get; }

	/// <summary>Gets whether any member can be left out.</summary>
	public bool HasExclusions => ExcludeKeys.Count > 0 || ExcludeGlobs.Length > 0;

	/// <summary>Validates options and parses their globs and pointers.</summary>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The resolved options.</returns>
	/// <exception cref="ArgumentException">An option is out of range or malformed; the parameter name is <c>options</c>.</exception>
	public static ResolvedOptions From(StructuredDiffOptions? options)
	{
		options ??= new StructuredDiffOptions();
		if (options.MaxDepth < 1 || options.MaxChanges < 1)
		{
			throw new ArgumentException("MaxDepth and MaxChanges must be positive.", nameof(options));
		}

		if (options.ListMode is not (StructuredListMode.Positional or StructuredListMode.Unordered))
		{
			throw new ArgumentException("ListMode is not a defined value.", nameof(options));
		}

		HashSet<string> keys = new(StringComparer.Ordinal);
		foreach (string? key in options.ExcludeKeys ?? [])
		{
			keys.Add(key ?? throw new ArgumentException("ExcludeKeys must not contain null.", nameof(options)));
		}

		List<PointerGlob> globs = [];
		foreach (string? text in options.ExcludePaths ?? [])
		{
			globs.Add(ParseGlob(text, "ExcludePaths", nameof(options)));
		}

		List<KeyEntry> entries = [];
		foreach (KeyValuePair<string, IReadOnlyList<string>> pair in options.KeyPaths ?? new Dictionary<string, IReadOnlyList<string>>())
		{
			entries.Add(ParseKeyEntry(pair.Key, pair.Value, nameof(options)));
		}

		KeyEntry[] ordered = [.. entries];
		Array.Sort(ordered, static (left, right) =>
		{
			int byLiterals = right.Glob.LiteralCount.CompareTo(left.Glob.LiteralCount);
			return byLiterals != 0 ? byLiterals : string.CompareOrdinal(left.Glob.Text, right.Glob.Text);
		});

		return new ResolvedOptions(keys, [.. globs], ordered, options.ListMode, options.MaxDepth, options.MaxChanges);
	}

	/// <summary>Determines whether an object member is left out by one of the globs.</summary>
	/// <param name="memberPath">The position of the member in its document.</param>
	/// <returns><see langword="true"/> when a glob matches the pointer of the member.</returns>
	public bool IsExcludedByGlob(PathNode memberPath)
	{
		memberPath.CollectTokens(_firstTokens);
		foreach (PointerGlob glob in ExcludeGlobs)
		{
			if (glob.IsMatch(_firstTokens))
			{
				return true;
			}
		}

		return false;
	}

	/// <summary>Finds the key entry that applies to a list.</summary>
	/// <param name="first">The position of the list in one document.</param>
	/// <param name="second">The position of the list in the other document, when it has one.</param>
	/// <returns>The entry whose glob matches either position, the most specific first; <see langword="null"/> when none does.</returns>
	public KeyEntry? FindKeyEntry(PathNode first, PathNode? second)
	{
		if (KeyEntries.Length == 0)
		{
			return null;
		}

		first.CollectTokens(_firstTokens);
		second?.CollectTokens(_secondTokens);
		foreach (KeyEntry entry in KeyEntries)
		{
			if (entry.Glob.IsMatch(_firstTokens) || (second is not null && entry.Glob.IsMatch(_secondTokens)))
			{
				return entry;
			}
		}

		return null;
	}

	private static PointerGlob ParseGlob(string? text, string option, string parameterName)
	{
		if (text is null)
		{
			throw new ArgumentException($"{option} must not contain null.", parameterName);
		}

		return PointerGlob.TryParse(text, out PointerGlob? glob)
			? glob
			: throw new ArgumentException($"{option} entry '{text}' is not a pointer glob: it must be empty or start with a slash, and a tilde must be followed by 0 or 1.", parameterName);
	}

	private static KeyEntry ParseKeyEntry(string listGlob, IReadOnlyList<string>? pointers, string parameterName)
	{
		PointerGlob glob = ParseGlob(listGlob, "KeyPaths", parameterName);
		if (pointers is null || pointers.Count == 0)
		{
			throw new ArgumentException($"KeyPaths entry '{listGlob}' needs at least one key pointer.", parameterName);
		}

		string[] written = new string[pointers.Count];
		string[][] tokens = new string[pointers.Count][];
		for (int i = 0; i < pointers.Count; i++)
		{
			string pointer = pointers[i] ?? throw new ArgumentException($"KeyPaths entry '{listGlob}' must not contain a null key pointer.", parameterName);
			if (!JsonPointers.TryParse(pointer, out string[] parsed))
			{
				throw new ArgumentException($"KeyPaths entry '{listGlob}' has the key pointer '{pointer}', which is not a pointer: it must be empty or start with a slash, and a tilde must be followed by 0 or 1.", parameterName);
			}

			written[i] = pointer;
			tokens[i] = parsed;
		}

		return new KeyEntry(glob, written, tokens);
	}
}
