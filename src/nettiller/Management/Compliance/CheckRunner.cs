// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>What a check says, and the lines it says it from.</summary>
/// <param name="Outcome"><see cref="ComplianceOutcome.Passed"/>, <see cref="ComplianceOutcome.Failed"/> or <see cref="ComplianceOutcome.Error"/>.</param>
/// <param name="Lines">The indexes of the lines, in <see cref="EvaluatedConfiguration.Lines"/>.</param>
internal readonly record struct CheckResult(ComplianceOutcome Outcome, IReadOnlyList<int> Lines);

/// <summary>
/// Asks the checks of the rules of one configuration.
/// </summary>
/// <remarks>
/// <para>
/// A check passes only on what was read. Where it would pass because nothing was found, or on a match that reads a mask, and a mask could hide the answer, it gives
/// an error. A failure that was read stays a failure.
/// </para>
/// </remarks>
/// <param name="configuration">The configuration.</param>
internal sealed class CheckRunner(EvaluatedConfiguration configuration)
{
	/// <summary>Asks a check of a range of lines.</summary>
	/// <param name="check">The check.</param>
	/// <param name="start">The first line.</param>
	/// <param name="end">The index after the last line.</param>
	/// <returns>The result.</returns>
	internal CheckResult Run(ComplianceCheck check, int start, int end) => check.Kind switch
	{
		ComplianceCheckKind.Present => Present(check, start, end),
		ComplianceCheckKind.Absent => Absent(check, start, end),
		ComplianceCheckKind.Section => Section(check, start, end),
		ComplianceCheckKind.Ordered => Ordered(check.Lines, start, end),
		_ => new CheckResult(ComplianceOutcome.Error, []),
	};

	private LineMatch Match(string? literal, System.Text.RegularExpressions.Regex? expression, int index)
	{
		EvaluatedLine line = configuration.Lines[index];
		if (line.IsKeyBody)
		{
			return LineMatch.No;
		}

		LineMatch match = LineMatcher.Match(literal, expression, line);

		// A line that may be deactivated can fail a check and cannot pass one, as a match that reads a mask.
		return match == LineMatch.Yes && line.MayBeInactive ? LineMatch.Uncertain : match;
	}

	private CheckResult Present(ComplianceCheck check, int start, int end)
	{
		List<int> uncertain = [];
		for (int index = start; index < end; index++)
		{
			switch (Match(check.Literal, check.Expression, index))
			{
				case LineMatch.Yes:
					return new CheckResult(ComplianceOutcome.Passed, [index]);
				case LineMatch.Uncertain:
					uncertain.Add(index);
					break;
				default:
					break;
			}
		}

		return new CheckResult(uncertain.Count > 0 ? ComplianceOutcome.Error : ComplianceOutcome.Failed, uncertain);
	}

	private CheckResult Absent(ComplianceCheck check, int start, int end)
	{
		List<int> found = [];
		List<int> hidden = [];
		for (int index = start; index < end; index++)
		{
			switch (Match(check.Literal, check.Expression, index))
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

	private CheckResult Section(ComplianceCheck check, int start, int end)
	{
		List<int> failed = [];
		List<int> unread = [];
		bool found = false;
		for (int index = start; index < end; index++)
		{
			LineMatch parent = Match(check.Literal, check.Expression, index);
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
			foreach (ComplianceCheck inner in check.Checks)
			{
				CheckResult result = Run(inner, index + 1, configuration.Lines[index].BlockEnd);
				if (result.Outcome != ComplianceOutcome.Passed)
				{
					List<int> lines = result.Outcome == ComplianceOutcome.Failed ? failed : unread;
					lines.Add(index);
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
		int previous = start - 1;
		foreach (ComplianceLinePattern step in steps)
		{
			List<int> uncertain = [];
			int next = -1;
			for (int index = previous + 1; index < end && next < 0; index++)
			{
				LineMatch match = Match(step.Literal, step.Expression, index);
				if (match == LineMatch.Yes)
				{
					next = index;
				}
				else if (match == LineMatch.Uncertain)
				{
					uncertain.Add(index);
				}
			}

			if (next < 0)
			{
				return new CheckResult(uncertain.Count > 0 ? ComplianceOutcome.Error : ComplianceOutcome.Failed, uncertain.Count > 0 ? uncertain : chosen);
			}

			chosen.Add(next);
			previous = next;
		}

		List<int> hidden = [];
		for (int step = 1; step < steps.Count; step++)
		{
			for (int index = start; index < chosen[step - 1]; index++)
			{
				LineMatch match = Match(steps[step].Literal, steps[step].Expression, index);
				if (match == LineMatch.No || steps.Take(step).Any(earlier => Match(earlier.Literal, earlier.Expression, index) == LineMatch.Yes))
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
