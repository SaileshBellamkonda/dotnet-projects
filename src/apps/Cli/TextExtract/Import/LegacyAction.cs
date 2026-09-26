// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.TextExtract.Import;

/// <summary>
/// The result of reading the action of a rule line: the TextExtract actions, or the reason it cannot be translated.
/// </summary>
internal sealed class LegacyAction
{
	private LegacyAction(IReadOnlyList<string> actions, string? failureCode)
	{
		Actions = actions;
		FailureCode = failureCode;
	}

	/// <summary>
	/// Gets the TextExtract actions in the order they are written: the record action first, then the flow action.
	/// </summary>
	internal IReadOnlyList<string> Actions { get; }

	/// <summary>
	/// Gets the code of the failure: <c>TX3024</c> for an action that cannot be read, <c>TX3028</c> for Continue with a
	/// state; <see langword="null"/> when the action was read.
	/// </summary>
	internal string? FailureCode { get; }

	/// <summary>
	/// Creates the result of an action that was read.
	/// </summary>
	/// <param name="actions">The TextExtract actions; empty for a rule without effect.</param>
	/// <returns>The result.</returns>
	internal static LegacyAction Success(IReadOnlyList<string> actions) => new(actions, null);

	/// <summary>
	/// Creates the result of an action that failed.
	/// </summary>
	/// <param name="failureCode">The code of the failure.</param>
	/// <returns>The result.</returns>
	internal static LegacyAction Failure(string failureCode) => new([], failureCode);
}
