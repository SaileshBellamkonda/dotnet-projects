// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Planning;

/// <summary>
/// Collects the problems of one validation, up to <see cref="NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES"/>, so that a caller fixes everything in one go.
/// </summary>
/// <remarks>
/// A problem past the bound is counted (<see cref="Reported"/>) but not kept, so a badly broken input does not produce an unbounded list. The checks of the planners add to a collector instead of
/// returning at the first problem; a check that depends on an earlier one compares <see cref="Reported"/> before and after, which still works once the bound is reached.
/// </remarks>
internal sealed class ValidationProblems
{
	private readonly List<string> _messages = [];

	/// <summary>
	/// Gets the problems kept, in the order they were found.
	/// </summary>
	/// <value>At most <see cref="NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES"/> problems.</value>
	public IReadOnlyList<string> Messages => _messages;

	/// <summary>
	/// Gets how many problems were reported, including those over the bound that are not kept.
	/// </summary>
	/// <value>The count of problems reported so far.</value>
	public int Reported { get; private set; }

	/// <summary>
	/// Records a problem.
	/// </summary>
	/// <param name="message">The problem, or <see langword="null"/> when the check found none, which records nothing.</param>
	public void Add(string? message)
	{
		if (message is null)
		{
			return;
		}

		Reported++;
		if (_messages.Count < NetTillerWorkflowConstants.MAX_VALIDATION_MESSAGES)
		{
			_messages.Add(message);
		}
	}

	/// <summary>
	/// Records a problem with a text in front of it.
	/// </summary>
	/// <param name="prefix">The text that locates the problem, for example <c>Target #2: </c>; empty for none.</param>
	/// <param name="message">The problem, or <see langword="null"/> when the check found none, which records nothing.</param>
	public void Add(string prefix, string? message)
		=> Add(message is null ? null : prefix + message);

	/// <summary>
	/// Runs a collecting check and returns the first problem it found.
	/// </summary>
	/// <param name="collect">The check; it adds to the collector it is given.</param>
	/// <returns>The first problem, or <see langword="null"/> when the check found none.</returns>
	public static string? First(Action<ValidationProblems> collect)
	{
		ArgumentNullException.ThrowIfNull(collect);
		ValidationProblems problems = new();
		collect(problems);
		return problems._messages.Count > 0 ? problems._messages[0] : null;
	}
}
