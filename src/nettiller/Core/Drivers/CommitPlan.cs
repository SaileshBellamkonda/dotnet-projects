// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// Which form of the commit a plan sends; it decides how the reply is judged.
/// </summary>
public enum CommitVariant
{
	/// <summary>An ordinary commit, with or without a comment.</summary>
	Plain = 0,

	/// <summary>A trial commit that the device rolls back unless it is confirmed.</summary>
	Confirmed = 1,

	/// <summary>A validation of the candidate that applies nothing, so a read that fails is a plain read failure.</summary>
	Check = 2,
}

/// <summary>
/// Everything the commit engine needs to write a commit and judge its reply: the line, the patterns of success, the questions, and the wait.
/// </summary>
/// <remarks>
/// <para>
/// The engine builds a plan from the <see cref="CommitSpec"/> of a platform and a <see cref="CommitRequest"/>. A driver whose commit has options of its own (a label, a replace, an and-quit) builds a plan itself, with an
/// object initializer or with <see cref="DeviceDriver.PlanOf"/>, and runs it through the same engine (see <see cref="DeviceDriver.CommitPlanAsync"/>), so the sending, the reading, and the judging are written once.
/// </para>
/// <para>
/// A plan needs a way to report success: at least one pattern in <see cref="SuccessPatterns"/>, or <see cref="EmptyReplyIsSuccess"/>. The two members decide this together, so a plan with neither is built, and
/// <see cref="DeviceDriver.CommitPlanAsync"/> refuses it with an <see cref="ArgumentException"/> before it writes anything.
/// </para>
/// </remarks>
public sealed record CommitPlan
{
	/// <summary>Gets the commit line.</summary>
	/// <value>One line of printable text that is not blank: it may hold tabs and may end in a line break.</value>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>; <see cref="ArgumentException.ParamName"/> is <c>Line</c>.</exception>
	/// <exception cref="ArgumentException">The value is blank, or holds a line break inside the text or another control character other than a tab; <see cref="ArgumentException.ParamName"/> is <c>Line</c>, and the message does not quote the line.</exception>
	/// <remarks>
	/// The line is checked where it is assigned, because it is written only after the configuration mode is entered. A blank line is refused too: it types the Enter key alone, which commits nothing, and an empty reply to it would read as a
	/// success where <see cref="EmptyReplyIsSuccess"/> is set.
	/// </remarks>
	public required string Line
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Line));
			if (string.IsNullOrWhiteSpace(value) || !Engine.CommandText.IsSingleLine(value))
			{
				throw new ArgumentException("The commit line must be one line that is not blank, without control characters other than a tab (a trailing line break is allowed).", nameof(Line));
			}

			field = value;
		}
	}

	/// <summary>Gets the form of the commit.</summary>
	public CommitVariant Variant { get; init; }

	/// <summary>Gets the time to wait for each reply.</summary>
	/// <value>A positive time.</value>
	/// <exception cref="ArgumentOutOfRangeException">The value is zero or negative; <see cref="ArgumentException.ParamName"/> is <c>Timeout</c>.</exception>
	/// <remarks>
	/// The time reaches the read as it is, so zero does not mean without a limit here. A wait for which zero means that (<see cref="CommitRequest.Timeout"/>) is converted with <see cref="DeviceDriver.ReadBudget"/> first. A time that is not
	/// positive is refused where it is assigned, because the read that would refuse it comes after the commit line is written.
	/// </remarks>
	public required TimeSpan Timeout
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(value, TimeSpan.Zero, nameof(Timeout));

			field = value;
		}
	}

	/// <summary>Gets the patterns of which one must match the reply of a successful commit.</summary>
	/// <value>Regular expressions, none of them <see langword="null"/>; empty by default. A plan whose list is empty needs <see cref="EmptyReplyIsSuccess"/>, or it is refused when it is run.</value>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>; <see cref="ArgumentException.ParamName"/> is <c>SuccessPatterns</c>.</exception>
	/// <exception cref="ArgumentException">A pattern is <see langword="null"/> or is not a valid regular expression; <see cref="ArgumentException.ParamName"/> is <c>SuccessPatterns</c>, and the message names the index and quotes no pattern.</exception>
	/// <remarks>
	/// The list is checked where it is assigned, because the reply is judged only after the commit line is written; a later change of the list is not checked. An empty pattern and one that matches the empty string are accepted here, and make
	/// every reply that is not empty a success, so a description does not allow them (see <see cref="CommitSpec.SuccessPatterns"/>).
	/// </remarks>
	public IReadOnlyList<string> SuccessPatterns
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(SuccessPatterns));
			if (SuccessPatternProblem(value) is { } problem)
			{
				throw new ArgumentException(problem, nameof(SuccessPatterns));
			}

			field = value;
		}
	} = [];

	/// <summary>Gets whether an empty reply is a success.</summary>
	/// <value><see langword="false"/> by default. A plan without a success pattern needs <see langword="true"/>, or it is refused when it is run.</value>
	public bool EmptyReplyIsSuccess { get; init; }

	/// <summary>Gets the questions the device may ask.</summary>
	/// <value>Questions, none of them <see langword="null"/>; empty by default.</value>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>; <see cref="ArgumentException.ParamName"/> is <c>Questions</c>.</exception>
	/// <exception cref="ArgumentException">
	/// A question is <see langword="null"/>; or its <see cref="CommitQuestion.Pattern"/> cannot be watched for (it is <see langword="null"/> or empty, is not a valid regular expression for its options, or matches the empty string); or its
	/// <see cref="CommitQuestion.Answer"/> is <see langword="null"/> or is not one line without control characters other than a tab (a trailing line break is allowed). <see cref="ArgumentException.ParamName"/> is <c>Questions</c>, and the
	/// message names the index and the member and quotes neither a pattern nor an answer.
	/// </exception>
	/// <remarks>
	/// The list is checked where it is assigned, because the engine watches for a question and types its answer only after the commit line is written; a question that the device would never ask is checked too. A later change of the list is not
	/// checked.
	/// </remarks>
	public IReadOnlyList<CommitQuestion> Questions
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value, nameof(Questions));
			if (QuestionProblem(value) is { } problem)
			{
				throw new ArgumentException(problem, nameof(Questions));
			}

			field = value;
		}
	} = [];

	/// <summary>Gets whether an Enter key and the prompt that answers it come before the commit line.</summary>
	public bool ProbePromptFirst { get; init; }

	/// <summary>Gets whether the configuration mode is left before the reply is judged.</summary>
	public bool LeavesMode { get; init; }

	/// <summary>Gets whether sending the line can change the device; a check cannot.</summary>
	public bool HasEffect => Variant != CommitVariant.Check;

	// What the judge of the reply can use: it builds each pattern as a regular expression, and an empty pattern builds like any other.
	private static string? SuccessPatternProblem(IReadOnlyList<string> patterns)
	{
		for (int index = 0; index < patterns.Count; index++)
		{
			string? pattern = patterns[index];
			if (pattern is null)
			{
				return $"{nameof(SuccessPatterns)}[{index}] must not be null.";
			}

			if (pattern.Length > 0 && Engine.PatternCheck.Problem(pattern, RegexOptions.None, mayMatchEmpty: true) is { } reason)
			{
				return $"{nameof(SuccessPatterns)}[{index}] {reason}.";
			}
		}

		return null;
	}

	// What happens to a question after the commit line: the read that watches for it checks the pattern, and the answer is written as one line.
	private static string? QuestionProblem(IReadOnlyList<CommitQuestion> questions)
	{
		for (int index = 0; index < questions.Count; index++)
		{
			if (questions[index] is not { } question)
			{
				return $"{nameof(Questions)}[{index}] must not be null.";
			}

			if (Engine.PatternCheck.Problem(question.Pattern, question.Options) is { } reason)
			{
				return $"{nameof(Questions)}[{index}].{nameof(CommitQuestion.Pattern)} {reason}.";
			}

			if (question.Answer is null || !Engine.CommandText.IsSingleLine(question.Answer))
			{
				return $"{nameof(Questions)}[{index}].{nameof(CommitQuestion.Answer)} must be one line without control characters other than a tab.";
			}
		}

		return null;
	}
}
