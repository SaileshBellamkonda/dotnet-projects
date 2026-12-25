// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>What a check says, and the lines it says it from.</summary>
/// <param name="Outcome"><see cref="ComplianceOutcome.Passed"/>, <see cref="ComplianceOutcome.Failed"/> or <see cref="ComplianceOutcome.Error"/>.</param>
/// <param name="Lines">The indexes of the lines, in <see cref="EvaluatedConfiguration.Lines"/>: in order, each once, and no more than evidence shows.</param>
internal readonly record struct CheckResult(ComplianceOutcome Outcome, IReadOnlyList<int> Lines);

/// <summary>
/// Asks the checks of one rule of one configuration.
/// </summary>
/// <remarks>
/// <para>
/// A check passes only on what was read. Where it would pass because nothing was found, or on a match that reads a mask, and a mask could hide the answer, it gives
/// an error. Where a line that it asks for is not found and a mask could hide it, it gives an error too. A failure that was read stays a failure.
/// </para>
/// <para>
/// Each pattern is matched against a line at most once and each check of a block is asked once, so that sections inside sections over blocks inside blocks do not
/// multiply the work.
/// </para>
/// </remarks>
/// <param name="configuration">The configuration.</param>
internal sealed class CheckRunner(EvaluatedConfiguration configuration)
{
	// For each pattern, what it said about each line: 0 where it was not asked yet, else the answer plus one.
	private readonly Dictionary<object, byte[]> _matches = new(ReferenceEqualityComparer.Instance);

	// For each check and first line of a block, what the check said. The first line of a block gives its end.
	private readonly Dictionary<(ComplianceCheck Check, int Start), CheckResult> _results = [];

	/// <summary>Gets how often a pattern was matched against a line.</summary>
	internal long Matches { get; private set; }

	/// <summary>Asks a check of a range of lines.</summary>
	/// <param name="check">The check.</param>
	/// <param name="start">The first line.</param>
	/// <param name="end">The index after the last line: the end of the block that starts at <paramref name="start"/>, or of all lines.</param>
	/// <returns>The result.</returns>
	internal CheckResult Run(ComplianceCheck check, int start, int end)
	{
		if (_results.TryGetValue((check, start), out CheckResult known))
		{
			return known;
		}

		CheckResult result = check.Kind switch
		{
			ComplianceCheckKind.Present => Present(check, start, end),
			ComplianceCheckKind.Absent => Absent(check, start, end),
			ComplianceCheckKind.Section => Section(check, start, end),
			ComplianceCheckKind.Ordered => Ordered(check.Lines, start, end),
			_ => new CheckResult(ComplianceOutcome.Error, []),
		};

		// Evidence shows the first lines only, so the rest is not carried up through the sections.
		result = result with { Lines = result.Lines.Distinct().Order().Take(ComplianceEvaluator.MAX_EVIDENCE_LINES).ToArray() };
		_results[(check, start)] = result;
		return result;
	}

	private LineMatch Match(object pattern, string? literal, System.Text.RegularExpressions.Regex? expression, int index)
	{
		if (!_matches.TryGetValue(pattern, out byte[]? answers))
		{
			answers = new byte[configuration.Lines.Count];
			_matches[pattern] = answers;
		}

		if (answers[index] == 0)
		{
			answers[index] = (byte)(1 + (int)Ask(literal, expression, configuration.Lines[index]));
		}

		return (LineMatch)(answers[index] - 1);
	}

	private LineMatch Ask(string? literal, System.Text.RegularExpressions.Regex? expression, EvaluatedLine line)
	{
		if (line.IsKeyBody)
		{
			return LineMatch.No;
		}

		Matches++;
		LineMatch match = LineMatcher.Match(literal, expression, line);

		// A line that may be deactivated can fail a check and cannot pass one, as a match that reads a mask.
		return match == LineMatch.Yes && line.MayBeInactive ? LineMatch.Uncertain : match;
	}

	private CheckResult Present(ComplianceCheck check, int start, int end)
	{
		List<int> undecided = [];
		for (int index = start; index < end; index++)
		{
			LineMatch match = Match(check, check.Literal, check.Expression, index);
			if (match == LineMatch.Yes)
			{
				return new CheckResult(ComplianceOutcome.Passed, [index]);
			}

			if (match != LineMatch.No)
			{
				undecided.Add(index);
			}
		}

		return new CheckResult(undecided.Count > 0 ? ComplianceOutcome.Error : ComplianceOutcome.Failed, undecided);
	}

	private CheckResult Absent(ComplianceCheck check, int start, int end)
	{
		List<int> found = [];
		List<int> hidden = [];
		for (int index = start; index < end; index++)
		{
			switch (check.Lines.Count == 0 ? Match(check, check.Literal, check.Expression, index) : MatchAny(check.Lines, index))
			{
				case LineMatch.Yes or LineMatch.Uncertain:
					found.Add(index);
					break;
				case LineMatch.Hidden:
					hidden.Add(index);
					break;
				default:
					break;
			}
		}

		return found.Count > 0 ? new CheckResult(ComplianceOutcome.Failed, found)
			: hidden.Count > 0 ? new CheckResult(ComplianceOutcome.Error, hidden)
			: new CheckResult(ComplianceOutcome.Passed, []);
	}

	// The surest answer that one of several patterns gives of a line: a match, then one that reads a mask, then a line that a mask leaves open.
	private LineMatch MatchAny(IReadOnlyList<ComplianceLinePattern> patterns, int index)
	{
		LineMatch surest = LineMatch.No;
		foreach (ComplianceLinePattern pattern in patterns)
		{
			LineMatch match = Match(pattern, pattern.Literal, pattern.Expression, index);
			if (match == LineMatch.Yes)
			{
				return match;
			}

			surest = match == LineMatch.Uncertain || surest == LineMatch.No ? match : surest;
		}

		return surest;
	}

	// What a block says about holding a line, and the first line that says it.
	private (LineMatch Match, int Line) Holds(ComplianceLinePattern pattern, int start, int end)
	{
		(LineMatch Match, int Line) open = (LineMatch.No, -1);
		for (int index = start; index < end; index++)
		{
			LineMatch match = Match(pattern, pattern.Literal, pattern.Expression, index);
			if (match == LineMatch.Yes)
			{
				return (match, index);
			}

			if (match != LineMatch.No && open.Match == LineMatch.No)
			{
				open = (match, index);
			}
		}

		return open;
	}

	private CheckResult Section(ComplianceCheck check, int start, int end)
	{
		List<int> failed = [];
		List<int> unread = [];
		bool found = false;
		for (int index = start; index < end; index++)
		{
			LineMatch parent = Match(check, check.Literal, check.Expression, index);
			if (parent == LineMatch.No)
			{
				continue;
			}

			// A parent that a mask may hide, or that matched through one, leaves it open which blocks there are.
			if (parent != LineMatch.Yes)
			{
				unread.Add(index);
			}

			if (parent == LineMatch.Hidden)
			{
				continue;
			}

			found = true;
			(LineMatch Match, int Line) condition = check.When is null ? (LineMatch.Yes, -1) : Holds(check.When, index + 1, configuration.Lines[index].BlockEnd);
			if (condition.Match == LineMatch.No)
			{
				continue;
			}

			foreach (ComplianceCheck inner in check.Checks)
			{
				CheckResult result = Run(inner, index + 1, configuration.Lines[index].BlockEnd);
				if (result.Outcome != ComplianceOutcome.Passed)
				{
					// Where it is open whether the block is asked at all, what would fail it is undecided.
					List<int> lines = result.Outcome == ComplianceOutcome.Failed && condition.Match == LineMatch.Yes ? failed : unread;
					lines.Add(index);
					if (condition.Line >= 0)
					{
						lines.Add(condition.Line);
					}

					lines.AddRange(result.Lines);
				}
			}
		}

		return failed.Count > 0 ? new CheckResult(ComplianceOutcome.Failed, failed)
			: unread.Count > 0 ? new CheckResult(ComplianceOutcome.Error, unread)
			: new CheckResult(!found && check.RequireSection ? ComplianceOutcome.Failed : ComplianceOutcome.Passed, []);
	}

	// The lines must be found one after the other, and no line of a later step may stand before the lines of the earlier ones, as a deny before a permit would.
	private CheckResult Ordered(IReadOnlyList<ComplianceLinePattern> steps, int start, int end)
	{
		List<int> chosen = new(steps.Count);

		// The lines that were passed over and might be a step. With one of an earlier step read there, a later step might be found after it.
		List<int> undecided = [];
		int previous = start - 1;
		foreach (ComplianceLinePattern step in steps)
		{
			int next = -1;
			for (int index = previous + 1; index < end && next < 0; index++)
			{
				LineMatch match = Match(step, step.Literal, step.Expression, index);
				if (match == LineMatch.Yes)
				{
					next = index;
				}
				else if (match != LineMatch.No)
				{
					undecided.Add(index);
				}
			}

			if (next < 0)
			{
				return undecided.Count > 0 ? new CheckResult(ComplianceOutcome.Error, undecided) : new CheckResult(ComplianceOutcome.Failed, chosen);
			}

			chosen.Add(next);
			previous = next;
		}

		// Whether a line, counted from the first one, is one of an earlier step, which excuses it for a later one. It is as long as the lines that are looked at, not
		// as the configuration: this is asked once for every block.
		bool[] earlier = new bool[steps.Count > 1 ? chosen[^1] - start : 0];
		List<int> hidden = [];
		for (int step = 1; step < steps.Count; step++)
		{
			for (int offset = 0; offset < earlier.Length; offset++)
			{
				earlier[offset] |= Match(steps[step - 1], steps[step - 1].Literal, steps[step - 1].Expression, start + offset) == LineMatch.Yes;
			}

			for (int index = start; index < chosen[step - 1]; index++)
			{
				LineMatch match = Match(steps[step], steps[step].Literal, steps[step].Expression, index);
				if (match == LineMatch.No || earlier[index - start])
				{
					continue;
				}

				if (match != LineMatch.Hidden)
				{
					return new CheckResult(ComplianceOutcome.Failed, [index, .. chosen]);
				}

				hidden.Add(index);
			}
		}

		return hidden.Count > 0 ? new CheckResult(ComplianceOutcome.Error, hidden) : new CheckResult(ComplianceOutcome.Passed, chosen);
	}
}
