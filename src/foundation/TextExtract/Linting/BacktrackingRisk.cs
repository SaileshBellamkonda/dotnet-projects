// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract.Linting;

/// <summary>
/// The shape of a pattern that may backtrack catastrophically.
/// </summary>
internal enum BacktrackingRisk
{
	/// <summary>
	/// No risk was found. From <see cref="BacktrackingAnalyzer.Find"/> this includes a pattern that the check could not model.
	/// </summary>
	None = 0,

	/// <summary>
	/// A repeated group holds a repetition (of a character or of a group that repeats itself) whose characters can also start what comes next in the group or the next repetition of the group, so the same text can be split between the repetitions in many ways.
	/// </summary>
	NestedRepetition = 1,

	/// <summary>
	/// A repeated group has two alternatives that can match the same text.
	/// </summary>
	OverlappingAlternatives = 2,

	/// <summary>
	/// The check could not examine the whole pattern. Only <see cref="BacktrackingAnalyzer.FindForAdmission"/> gives this value.
	/// </summary>
	NotExamined = 3,
}
