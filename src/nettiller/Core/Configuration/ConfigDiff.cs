// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Computes a line-based diff between two configuration texts.
/// </summary>
/// <remarks>
/// <para>
/// The diff uses Myers' O(ND) algorithm on lines mapped to integers, after stripping the common prefix and suffix, so
/// two configurations that differ in a few lines are cheap to compare however large they are. The work is bounded:
/// when either side has more than <see cref="ConfigDiffOptions.MaxLines"/> lines, or the edit script would exceed
/// <see cref="ConfigDiffOptions.MaxEditDistance"/>, the result is a summary with <see cref="ConfigDiffResult.TooLarge"/>
/// set instead of a diff. Output is deterministic for a given input.
/// </para>
/// <para>
/// Lines are split on <c>\n</c>, <c>\r\n</c>, and <c>\r</c>; a final terminator does not add an empty line. Lines that
/// match an <see cref="ConfigDiffOptions.IgnorePatterns"/> pattern are removed from both sides before comparing, while
/// reported line numbers still refer to the original texts.
/// </para>
/// </remarks>
public static class ConfigDiff
{
	private static readonly TimeSpan _matchTimeout = TimeSpan.FromMilliseconds(500);

	/// <summary>Compares two configuration texts.</summary>
	/// <param name="oldText">The old text; <see langword="null"/> is treated as empty.</param>
	/// <param name="newText">The new text; <see langword="null"/> is treated as empty.</param>
	/// <param name="options">The options, or <see langword="null"/> for the defaults.</param>
	/// <returns>The diff result.</returns>
	/// <exception cref="ArgumentException">Thrown when an ignore pattern is not a valid regular expression or an option is out of range (<see cref="ConfigDiffOptions.MaxEditDistance"/> above <see cref="ConfigDiffOptions.MAX_SUPPORTED_EDIT_DISTANCE"/> included).</exception>
	/// <exception cref="RegexMatchTimeoutException">Thrown when an ignore pattern that only the backtracking engine can run
	/// (it has a construct that engine lacks, such as a lookaround or a back reference) exceeds its match timeout. A
	/// pattern the linear-time engine can run never times out in practice.</exception>
	public static ConfigDiffResult Compare(string? oldText, string? newText, ConfigDiffOptions? options = null)
	{
		options ??= new ConfigDiffOptions();
		if (options.ContextLines < 0)
		{
			throw new ArgumentException("ContextLines must not be negative.", nameof(options));
		}

		if (options.MaxEditDistance < 1 || options.MaxLines < 1)
		{
			throw new ArgumentException("MaxEditDistance and MaxLines must be positive.", nameof(options));
		}

		// The search keeps a snapshot per edit it tries: memory grows with the square of the distance.
		if (options.MaxEditDistance > ConfigDiffOptions.MAX_SUPPORTED_EDIT_DISTANCE)
		{
			throw new ArgumentException($"MaxEditDistance must not exceed {ConfigDiffOptions.MAX_SUPPORTED_EDIT_DISTANCE}: the diff's memory grows with its square.", nameof(options));
		}

		Regex[] ignore = CompileIgnore(options.IgnorePatterns);
		Side oldSide = Split(oldText, ignore);
		Side newSide = Split(newText, ignore);
		if (oldSide.Count > options.MaxLines || newSide.Count > options.MaxLines)
		{
			return Summarize(oldSide, newSide);
		}

		Dictionary<string, int> ids = new(StringComparer.Ordinal);
		int[] a = Intern(oldSide, ids);
		int[] b = Intern(newSide, ids);

		int prefix = 0;
		int limit = Math.Min(a.Length, b.Length);
		while (prefix < limit && a[prefix] == b[prefix])
		{
			prefix++;
		}

		int suffix = 0;
		while (suffix < limit - prefix && a[a.Length - 1 - suffix] == b[b.Length - 1 - suffix])
		{
			suffix++;
		}

		int[] midA = a[prefix..(a.Length - suffix)];
		int[] midB = b[prefix..(b.Length - suffix)];
		List<Edit>? script = midA.Length == 0 || midB.Length == 0
			? TrivialScript(midA.Length, midB.Length)
			: Myers(midA, midB, options.MaxEditDistance);
		if (script is null)
		{
			return Summarize(oldSide, newSide);
		}

		if (script.Count == 0)
		{
			return new ConfigDiffResult { AreEqual = true };
		}

		List<Op> ops = BuildOps(script, prefix, a.Length - suffix, b.Length - suffix, a.Length, b.Length);
		int added = 0;
		int removed = 0;
		foreach (Edit edit in script)
		{
			if (edit.Kind == ConfigDiffLineKind.Added)
			{
				added++;
			}
			else
			{
				removed++;
			}
		}

		return new ConfigDiffResult
		{
			AreEqual = false,
			AddedCount = added,
			RemovedCount = removed,
			Hunks = BuildHunks(ops, oldSide, newSide, options.ContextLines),
		};
	}

	private static Regex[] CompileIgnore(IReadOnlyList<string>? patterns)
	{
		if (patterns is null || patterns.Count == 0)
		{
			return [];
		}

		List<Regex> compiled = new(patterns.Count);
		foreach (string pattern in patterns)
		{
			if (string.IsNullOrWhiteSpace(pattern))
			{
				continue;
			}

			try
			{
				compiled.Add(Engine.PatternCache.Build(pattern, RegexOptions.CultureInvariant, _matchTimeout));
			}
			catch (ArgumentException ex)
			{
				throw new ArgumentException("An ignore pattern is not a valid regular expression.", nameof(patterns), ex);
			}
		}

		return [.. compiled];
	}

	private static Side Split(string? text, Regex[] ignore)
	{
		List<string> lines = [];
		List<int> numbers = [];
		if (!string.IsNullOrEmpty(text))
		{
			int position = 0;
			int number = 0;
			while (position < text.Length)
			{
				int index = text.AsSpan(position).IndexOfAny('\r', '\n');
				int end = index < 0 ? text.Length : position + index;
				ReadOnlySpan<char> line = text.AsSpan(position, end - position);
				position = end < text.Length && text[end] == '\r' && end + 1 < text.Length && text[end + 1] == '\n' ? end + 2 : end + 1;
				number++;

				if (IsIgnored(ignore, line))
				{
					continue;
				}

				lines.Add(line.ToString());
				numbers.Add(number);
			}
		}

		return new Side([.. lines], [.. numbers]);
	}

	private static bool IsIgnored(Regex[] ignore, ReadOnlySpan<char> line)
	{
		foreach (Regex pattern in ignore)
		{
			if (pattern.IsMatch(line))
			{
				return true;
			}
		}

		return false;
	}

	private static int[] Intern(Side side, Dictionary<string, int> ids)
	{
		int[] result = new int[side.Count];
		for (int i = 0; i < result.Length; i++)
		{
			string text = side.Lines[i];
			if (!ids.TryGetValue(text, out int id))
			{
				id = ids.Count;
				ids[text] = id;
			}

			result[i] = id;
		}

		return result;
	}

	private static ConfigDiffResult Summarize(Side oldSide, Side newSide)
	{
		Dictionary<string, int> balance = new(StringComparer.Ordinal);
		foreach (string line in oldSide.Lines)
		{
			balance[line] = balance.GetValueOrDefault(line) + 1;
		}

		foreach (string line in newSide.Lines)
		{
			balance[line] = balance.GetValueOrDefault(line) - 1;
		}

		int added = 0;
		int removed = 0;
		foreach (int delta in balance.Values)
		{
			if (delta > 0)
			{
				removed += delta;
			}
			else
			{
				added -= delta;
			}
		}

		return new ConfigDiffResult { TooLarge = true, AddedCount = added, RemovedCount = removed };
	}

	private static List<Edit> TrivialScript(int oldLength, int newLength)
	{
		List<Edit> script = new(oldLength + newLength);
		for (int i = 0; i < oldLength; i++)
		{
			script.Add(new Edit(ConfigDiffLineKind.Removed, i));
		}

		for (int j = 0; j < newLength; j++)
		{
			script.Add(new Edit(ConfigDiffLineKind.Added, j));
		}

		return script;
	}

	/// <summary>Runs Myers' shortest-edit-script algorithm; returns <see langword="null"/> when the script would exceed <paramref name="maxDistance"/>.</summary>
	private static List<Edit>? Myers(int[] a, int[] b, int maxDistance)
	{
		int n = a.Length;
		int m = b.Length;
		int cap = Math.Min(n + m, maxDistance);
		int offset = cap + 1;
		int[] v = new int[(2 * cap) + 3];
		List<int[]> trace = new(Math.Min(cap + 1, 1024));
		int found = -1;

		for (int d = 0; d <= cap && found < 0; d++)
		{
			int[] snapshot = new int[(2 * d) + 1];
			Array.Copy(v, offset - d, snapshot, 0, snapshot.Length);
			trace.Add(snapshot);

			for (int k = -d; k <= d; k += 2)
			{
				int x = k == -d || (k != d && v[offset + k - 1] < v[offset + k + 1])
					? v[offset + k + 1]
					: v[offset + k - 1] + 1;
				int y = x - k;
				while (x < n && y < m && a[x] == b[y])
				{
					x++;
					y++;
				}

				v[offset + k] = x;
				if (x >= n && y >= m)
				{
					found = d;
					break;
				}
			}
		}

		if (found < 0)
		{
			return null;
		}

		List<Edit> reversed = new(found);
		int cx = n;
		int cy = m;
		for (int d = found; d > 0; d--)
		{
			int[] state = trace[d];
			int k = cx - cy;
			int previousK = k == -d || (k != d && state[k - 1 + d] < state[k + 1 + d]) ? k + 1 : k - 1;
			int previousX = state[previousK + d];
			int previousY = previousX - previousK;
			while (cx > previousX && cy > previousY)
			{
				cx--;
				cy--;
			}

			if (cx == previousX)
			{
				reversed.Add(new Edit(ConfigDiffLineKind.Added, previousY));
			}
			else
			{
				reversed.Add(new Edit(ConfigDiffLineKind.Removed, previousX));
			}

			cx = previousX;
			cy = previousY;
		}

		reversed.Reverse();
		return reversed;
	}

	/// <summary>Expands an edit script over the trimmed middle into the full operation list (with prefix and suffix as context).</summary>
	private static List<Op> BuildOps(List<Edit> script, int prefix, int oldMiddleEnd, int newMiddleEnd, int oldLength, int newLength)
	{
		List<Op> ops = new(oldLength + newLength);
		for (int i = 0; i < prefix; i++)
		{
			ops.Add(new Op(ConfigDiffLineKind.Context, i, i));
		}

		int oldIndex = prefix;
		int newIndex = prefix;
		foreach (Edit edit in script)
		{
			// Edit positions are relative to the trimmed middle.
			int position = prefix + edit.Index;
			if (edit.Kind == ConfigDiffLineKind.Removed)
			{
				while (oldIndex < position)
				{
					ops.Add(new Op(ConfigDiffLineKind.Context, oldIndex++, newIndex++));
				}

				ops.Add(new Op(ConfigDiffLineKind.Removed, oldIndex++, -1));
			}
			else
			{
				while (newIndex < position)
				{
					ops.Add(new Op(ConfigDiffLineKind.Context, oldIndex++, newIndex++));
				}

				ops.Add(new Op(ConfigDiffLineKind.Added, -1, newIndex++));
			}
		}

		while (oldIndex < oldMiddleEnd && newIndex < newMiddleEnd)
		{
			ops.Add(new Op(ConfigDiffLineKind.Context, oldIndex++, newIndex++));
		}

		while (oldIndex < oldLength && newIndex < newLength)
		{
			ops.Add(new Op(ConfigDiffLineKind.Context, oldIndex++, newIndex++));
		}

		return ops;
	}

	private static List<ConfigDiffHunk> BuildHunks(List<Op> ops, Side oldSide, Side newSide, int context)
	{
		List<ConfigDiffHunk> hunks = [];
		int index = 0;
		while (index < ops.Count)
		{
			if (ops[index].Kind == ConfigDiffLineKind.Context)
			{
				index++;
				continue;
			}

			// Found the first change of a hunk: extend backwards over context and forwards over merged changes.
			int start = index;
			int back = 0;
			while (start > 0 && back < context && ops[start - 1].Kind == ConfigDiffLineKind.Context)
			{
				start--;
				back++;
			}

			int end = index;
			int trailingContext = 0;
			int scan = index;
			while (scan < ops.Count)
			{
				if (ops[scan].Kind == ConfigDiffLineKind.Context)
				{
					trailingContext++;
					if (trailingContext > 2 * context)
					{
						break;
					}
				}
				else
				{
					trailingContext = 0;
					end = scan;
				}

				scan++;
			}

			int stop = Math.Min(ops.Count - 1, end + context);
			List<ConfigDiffLine> lines = new(stop - start + 1);
			int oldCount = 0;
			int newCount = 0;
			int firstOld = 0;
			int firstNew = 0;
			for (int i = start; i <= stop; i++)
			{
				Op op = ops[i];
				int? oldNumber = op.OldIndex >= 0 ? oldSide.Numbers[op.OldIndex] : null;
				int? newNumber = op.NewIndex >= 0 ? newSide.Numbers[op.NewIndex] : null;
				string text = op.OldIndex >= 0 ? oldSide.Lines[op.OldIndex] : newSide.Lines[op.NewIndex];
				lines.Add(new ConfigDiffLine(op.Kind, text, oldNumber, newNumber));
				if (oldNumber is not null)
				{
					firstOld = oldCount == 0 ? oldNumber.Value : firstOld;
					oldCount++;
				}

				if (newNumber is not null)
				{
					firstNew = newCount == 0 ? newNumber.Value : firstNew;
					newCount++;
				}
			}

			// A hunk side without lines starts at the last line before the hunk, per the unified diff convention.
			int leadOld = start > 0 ? LastNumberBefore(ops, start, oldSide.Numbers, isOld: true) : 0;
			int leadNew = start > 0 ? LastNumberBefore(ops, start, newSide.Numbers, isOld: false) : 0;
			hunks.Add(new ConfigDiffHunk(
				oldCount == 0 ? leadOld : firstOld,
				oldCount,
				newCount == 0 ? leadNew : firstNew,
				newCount,
				lines));
			index = stop + 1;
		}

		return hunks;
	}

	private static int LastNumberBefore(List<Op> ops, int start, int[] numbers, bool isOld)
	{
		for (int i = start - 1; i >= 0; i--)
		{
			int position = isOld ? ops[i].OldIndex : ops[i].NewIndex;
			if (position >= 0)
			{
				return numbers[position];
			}
		}

		return 0;
	}

	private sealed record Side(string[] Lines, int[] Numbers)
	{
		public int Count => Lines.Length;
	}

	private readonly record struct Edit(ConfigDiffLineKind Kind, int Index);

	private readonly record struct Op(ConfigDiffLineKind Kind, int OldIndex, int NewIndex);
}
