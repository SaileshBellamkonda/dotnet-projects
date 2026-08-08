// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// Looks in the text of a pattern for the shapes that make a backtracking regular-expression engine take exponential or high
/// polynomial time on a line that does not match.
/// </summary>
/// <remarks>
/// <para>
/// The check is a conservative heuristic over a small model of the pattern (<see cref="PatternParser"/>), not an analysis of the
/// engine. Two shapes are reported, each only inside a group that repeats without a greatest number:
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// a nested repetition: inside such a group, a repetition (of a character or of a group that itself repeats without a greatest
/// number) whose characters can also begin what comes next (the rest of the group or its next repetition), as in <c>(a+)+</c>,
/// <c>(.*)*</c>, <c>(\w+\s?)*</c>, <c>((a)+)+</c> or <c>((ab)+c?)+</c>;
/// </description>
/// </item>
/// <item>
/// <description>
/// overlapping alternatives: two alternatives that can match the same text, as in <c>(a|aa)+</c> or <c>(\d|\w)+</c>. Two
/// alternatives are compared element by element, a repetition being taken to match as often on both sides, so <c>\d+</c> and
/// <c>\d+-\d+</c>, or <c>[a-z]+\.</c> and <c>[a-z]+:</c>, which differ in a mandatory character, are not overlapping.
/// </description>
/// </item>
/// </list>
/// <para>
/// A group whose repetitions are told apart by a mandatory character that the repeated parts cannot match, such as <c>\S+(\s\S+)*</c>
/// or <c>\d+(\.\d+)*</c>, is not reported, and neither is such a group when an element after it can match the end of its last
/// repetition, as in <c>\S+(\s\S+)*\s*:</c>: the match then gives back characters of one repetition only, so the cost stays linear.
/// Plain repetitions outside such a group, such as <c>.*\s+</c>, are not reported either: they cost a polynomial of low degree at
/// worst, and the line and match limits bound them. Atomic groups and look-arounds are not looked into. The work is linear in the
/// size of the pattern except for the comparison of the alternatives of one group, which is bounded by <see cref="MAX_ALTERNATIVES"/>.
/// </para>
/// <para>
/// <see cref="Find"/> keeps silent about what it does not examine. <see cref="FindForAdmission"/> reports it instead, as
/// <see cref="BacktrackingRisk.NotExamined"/>.
/// </para>
/// <para>
/// A group that repeats without a greatest number, can stop after its first repetition and ends the pattern is not reported either,
/// when nothing after it can fail (an element that may occur zero times, such as <c>\s*</c>, cannot): the pattern is anchored at the
/// start only, so the match is complete when the loop ends and the engine never gives back what the group matched. The body of such
/// a group is looked into as a pattern of its own. A zero-width assertion after the group, such as <c>$</c> or a look-ahead, can fail
/// and so counts, and so does a group that must repeat at least twice, as in <c>(?:x(a+)+){2,}</c>: its second repetition can fail.
/// </para>
/// </remarks>
internal static class BacktrackingAnalyzer
{
	internal const int MAX_ALTERNATIVES = 32;

	/// <summary>
	/// Looks for a risky shape in a pattern.
	/// </summary>
	/// <param name="pattern">The text of the pattern, as the engine compiles it.</param>
	/// <returns>The first risky shape in the order of the pattern, or <see cref="BacktrackingRisk.None"/>.</returns>
	internal static BacktrackingRisk Find(string pattern)
	{
		PatternAlternation? root = PatternParser.TryParse(pattern);
		if (root is null)
		{
			return BacktrackingRisk.None;
		}

		return VisitAlternation(root, CharacterSet.Empty, false, true);
	}

	/// <summary>
	/// Looks for a risky shape in a pattern and fails closed: a pattern that is not examined in full is not taken to be free of risk.
	/// </summary>
	/// <param name="pattern">The text of the pattern, as the engine compiles it.</param>
	/// <returns>
	/// The shape that <see cref="Find"/> reports, when it reports one; otherwise <see cref="BacktrackingRisk.NotExamined"/> when some
	/// part of the pattern is not examined, and <see cref="BacktrackingRisk.None"/> when there is no such part.
	/// </returns>
	internal static BacktrackingRisk FindForAdmission(string pattern)
	{
		PatternAlternation? root = PatternParser.TryParse(pattern, out bool hasUnexaminedPart);
		if (root is null)
		{
			return BacktrackingRisk.NotExamined;
		}

		BacktrackingRisk risk = VisitAlternation(root, CharacterSet.Empty, false, true);
		if (risk != BacktrackingRisk.None)
		{
			return risk;
		}

		return hasUnexaminedPart || IsPassedOver(root, false) ? BacktrackingRisk.NotExamined : BacktrackingRisk.None;
	}

	// What the walk passes over although the parser read it, inside a repeated group: an atomic group that itself repeats without a
	// greatest number, because the walk skips every atomic group, and the alternatives over the bound, because they are not compared.
	private static bool IsPassedOver(PatternAlternation alternation, bool inRepeat)
	{
		if (inRepeat && alternation.Alternatives.Length > MAX_ALTERNATIVES)
		{
			return true;
		}

		foreach (PatternSequence alternative in alternation.Alternatives)
		{
			foreach (PatternItem item in alternative.Items)
			{
				if (item.IsOpaque)
				{
					if (inRepeat && item.IsUnbounded)
					{
						return true;
					}
				}
				else if (item.Group is not null && IsPassedOver(item.Group, inRepeat || item.IsUnbounded))
				{
					return true;
				}
			}
		}

		return false;
	}

	private static BacktrackingRisk VisitAlternation(PatternAlternation alternation, CharacterSet next, bool inRepeat, bool atTail)
	{
		foreach (PatternSequence alternative in alternation.Alternatives)
		{
			BacktrackingRisk risk = VisitSequence(alternative, next, inRepeat, atTail);
			if (risk != BacktrackingRisk.None)
			{
				return risk;
			}
		}

		return BacktrackingRisk.None;
	}

	// next: the characters that can follow this sequence inside the innermost repeated group when the rest of the sequence can match
	// the empty text, that is, the characters that start the next repetition of the group. inRepeat: whether there is such a group.
	// atTail: whether nothing that can fail follows the sequence, up to the end of the pattern.
	private static BacktrackingRisk VisitSequence(PatternSequence sequence, CharacterSet next, bool inRepeat, bool atTail)
	{
		PatternItem[] items = sequence.Items;
		CharacterSet[] restFirst = new CharacterSet[items.Length];
		bool[] restNullable = new bool[items.Length];
		bool[] restCannotFail = new bool[items.Length];
		CharacterSet accumulated = CharacterSet.Empty;
		bool nullable = true;
		bool cannotFail = atTail;
		for (int i = items.Length - 1; i >= 0; i--)
		{
			restFirst[i] = accumulated;
			restNullable[i] = nullable;
			restCannotFail[i] = cannotFail;
			accumulated = items[i].First.Union(items[i].IsNullable ? accumulated : CharacterSet.Empty);
			nullable &= items[i].IsNullable;
			cannotFail &= !items[i].IsZeroWidth && items[i].IsNullable;
		}

		for (int i = 0; i < items.Length; i++)
		{
			PatternItem item = items[i];
			if (item.IsZeroWidth || item.IsOpaque)
			{
				continue;
			}

			BacktrackingRisk risk = item.Group is null
				? VisitCharacter(item, restFirst[i], restNullable[i], next, inRepeat)
				: VisitGroup(item, item.Group, restFirst[i], restNullable[i], next, inRepeat, restCannotFail[i]);
			if (risk != BacktrackingRisk.None)
			{
				return risk;
			}
		}

		return BacktrackingRisk.None;
	}

	private static BacktrackingRisk VisitCharacter(PatternItem item, CharacterSet restFirst, bool restNullable, CharacterSet next, bool inRepeat)
	{
		if (inRepeat && item.IsUnbounded && Continues(item.Set, restFirst, restNullable, next))
		{
			return BacktrackingRisk.NestedRepetition;
		}

		return BacktrackingRisk.None;
	}

	private static BacktrackingRisk VisitGroup(
		PatternItem item,
		PatternAlternation group,
		CharacterSet restFirst,
		bool restNullable,
		CharacterSet next,
		bool inRepeat,
		bool atTail)
	{
		bool unbounded = item.IsUnbounded;

		// A group that must repeat at least twice cannot stop after its first repetition: the second can fail, and then the engine
		// gives back the first. Only a group that can stop after one repetition ends the match with nothing to fail after it.
		bool canStopAfterOne = item.Min <= 1;
		if (unbounded && atTail && canStopAfterOne)
		{
			// Nothing after the group can fail, so the match is complete when the loop ends: how the repetitions could be split between
			// the iterations never matters. What the body holds is looked into as a pattern of its own.
			return VisitAlternation(group, CharacterSet.Empty, false, true);
		}

		if (unbounded && inRepeat && Continues(group.First, restFirst, restNullable, next))
		{
			return BacktrackingRisk.NestedRepetition;
		}

		if ((unbounded || inRepeat) && group.Alternatives.Length > 1)
		{
			CharacterSet follow = restFirst.Union(restNullable ? next : CharacterSet.Empty).Union(unbounded ? group.First : CharacterSet.Empty);
			if (HasOverlappingAlternatives(group, follow))
			{
				return BacktrackingRisk.OverlappingAlternatives;
			}
		}

		return unbounded
			? VisitAlternation(group, group.First, true, false)
			: VisitAlternation(group, restFirst.Union(restNullable ? next : CharacterSet.Empty), inRepeat, atTail && canStopAfterOne);
	}

	// Whether a repetition that starts with the given characters can give some of them back to what comes next: the rest of the
	// sequence, or, when the rest can be empty, the next repetition of the enclosing group.
	private static bool Continues(CharacterSet repeated, CharacterSet restFirst, bool restNullable, CharacterSet next)
	{
		return repeated.Intersects(restFirst) || (restNullable && repeated.Intersects(next));
	}

	private static bool HasOverlappingAlternatives(PatternAlternation group, CharacterSet follow)
	{
		int count = Math.Min(group.Alternatives.Length, MAX_ALTERNATIVES);
		for (int first = 0; first < count; first++)
		{
			for (int second = first + 1; second < count; second++)
			{
				if (CanMatchTheSameText(group.Alternatives[first].Items, group.Alternatives[second].Items, follow))
				{
					return true;
				}
			}
		}

		return false;
	}

	// Walks two alternatives together. They can match the same text when every pair of elements shares a character until one
	// alternative ends and what is left of the other can start the text that follows the group (or nothing is left). A repetition is
	// taken to match as often on both sides, so two alternatives that differ in a mandatory element after a shared repetition, such as
	// \d+ and \d+-\d+, are told apart. An element that is not a plain character ends the walk with "no": the check keeps silent when
	// it does not know.
	private static bool CanMatchTheSameText(PatternItem[] left, PatternItem[] right, CharacterSet follow)
	{
		int l = 0;
		int r = 0;
		while (true)
		{
			l = SkipZeroWidth(left, l);
			r = SkipZeroWidth(right, r);
			if (l == left.Length)
			{
				return RestCanFollow(right, r, follow);
			}

			if (r == right.Length)
			{
				return RestCanFollow(left, l, follow);
			}

			PatternItem a = left[l];
			PatternItem b = right[r];
			if (a.Group is not null || b.Group is not null || !a.Set.Intersects(b.Set))
			{
				return false;
			}

			l++;
			r++;
		}
	}

	private static int SkipZeroWidth(PatternItem[] items, int index)
	{
		int i = index;
		while (i < items.Length && items[i].IsZeroWidth)
		{
			i++;
		}

		return i;
	}

	private static bool RestCanFollow(PatternItem[] items, int start, CharacterSet follow)
	{
		CharacterSet first = CharacterSet.Empty;
		for (int i = start; i < items.Length; i++)
		{
			first = first.Union(items[i].First);
			if (!items[i].IsNullable)
			{
				return first.Intersects(follow);
			}
		}

		return true;
	}
}
