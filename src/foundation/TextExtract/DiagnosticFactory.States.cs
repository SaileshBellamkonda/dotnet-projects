// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

internal static partial class DiagnosticFactory
{
	/// <summary>
	/// Creates the diagnostic for an at-end line without emit or discard.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0114</c> diagnostic.</returns>
	internal static Diagnostic MalformedAtEnd(int line, int column) =>
		Create(DiagnosticCodes.TX0114, DiagnosticSeverity.Error, "Expected: at-end emit  or  at-end discard.", line, column);

	/// <summary>
	/// Creates the diagnostic for a second at-end line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="firstLine">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0115</c> diagnostic.</returns>
	internal static Diagnostic DuplicateAtEnd(int line, int column, int firstLine) =>
		Create(DiagnosticCodes.TX0115, DiagnosticSeverity.Error, "at-end is already set at line " + Format(firstLine) + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a state line without a name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0201</c> diagnostic.</returns>
	internal static Diagnostic MalformedState(int line, int column) =>
		Create(DiagnosticCodes.TX0201, DiagnosticSeverity.Error, "Expected: state NAME.", line, column);

	/// <summary>
	/// Creates the diagnostic for an invalid state name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0202</c> diagnostic.</returns>
	internal static Diagnostic InvalidStateName(int line, int column, string name, int limit) =>
		Create(DiagnosticCodes.TX0202, DiagnosticSeverity.Error, "'" + TextCutter.Cut(name) + "' is not a valid state name: use letters, digits and underscores, at most " + Format(limit) + " characters.", line, column);

	/// <summary>
	/// Creates the diagnostic for a state name that repeats an earlier one.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="firstLine">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0203</c> diagnostic.</returns>
	internal static Diagnostic DuplicateState(int line, int column, string name, int firstLine) =>
		Create(DiagnosticCodes.TX0203, DiagnosticSeverity.Error, "State '" + TextCutter.Cut(name) + "' is already declared at line " + Format(firstLine) + ".", line, column);

	/// <summary>
	/// Creates the diagnostic for a template without states; it is positioned at 1:1.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0204</c> diagnostic.</returns>
	internal static Diagnostic NoStates(int line, int column) =>
		Create(DiagnosticCodes.TX0204, DiagnosticSeverity.Error, "The template declares no states.", line, column);

	/// <summary>
	/// Creates the diagnostic for a state beyond the state limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0205</c> diagnostic.</returns>
	internal static Diagnostic TooManyStates(int line, int column, int limit) =>
		Create(DiagnosticCodes.TX0205, DiagnosticSeverity.Error, "More than " + Format(limit) + " states are declared.", line, column);

	/// <summary>
	/// Creates the warning for a state that no rule goes to.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0206</c> diagnostic.</returns>
	internal static Diagnostic UnreachableState(int line, int column, string name) =>
		Create(DiagnosticCodes.TX0206, DiagnosticSeverity.Warning, "State '" + TextCutter.Cut(name) + "' is never the target of goto and is not the first state.", line, column);

	/// <summary>
	/// Creates the diagnostic for a match line before any state line.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0210</c> diagnostic.</returns>
	internal static Diagnostic RuleOutsideState(int line, int column) =>
		Create(DiagnosticCodes.TX0210, DiagnosticSeverity.Error, "A match line must follow a state line.", line, column);

	/// <summary>
	/// Creates the diagnostic for a match line without a pattern.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0211</c> diagnostic.</returns>
	internal static Diagnostic MalformedRule(int line, int column) =>
		Create(DiagnosticCodes.TX0211, DiagnosticSeverity.Error, "Expected: match PATTERN [then ACTION, ACTION, ...].", line, column);

	/// <summary>
	/// Creates the diagnostic for a token other than then after the pattern of a rule.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0212</c> diagnostic.</returns>
	internal static Diagnostic ExpectedThen(int line, int column) =>
		Create(DiagnosticCodes.TX0212, DiagnosticSeverity.Error, "Expected 'then' before the actions.", line, column);

	/// <summary>
	/// Creates the diagnostic for an unknown action.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="word">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0213</c> diagnostic.</returns>
	internal static Diagnostic UnknownAction(int line, int column, string word) =>
		Create(DiagnosticCodes.TX0213, DiagnosticSeverity.Error, "Unknown action '" + TextCutter.Cut(word) + "'; actions are emit, reset, reset-all, fall-through, goto, stop, finish and abort.", line, column);

	/// <summary>
	/// Creates the diagnostic for a goto without a state name.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0214</c> diagnostic.</returns>
	internal static Diagnostic MissingGotoTarget(int line, int column) =>
		Create(DiagnosticCodes.TX0214, DiagnosticSeverity.Error, "goto must be followed by a state name.", line, column);

	/// <summary>
	/// Creates the diagnostic for a malformed action list.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0215</c> diagnostic.</returns>
	internal static Diagnostic MalformedActionList(int line, int column) =>
		Create(DiagnosticCodes.TX0215, DiagnosticSeverity.Error, "Actions are separated by single commas and the list must not end with a comma.", line, column);

	/// <summary>
	/// Creates the diagnostic for two record actions or two flow actions in one rule.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="later">The value that fills the placeholder of the message.</param>
	/// <param name="earlier">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0216</c> diagnostic.</returns>
	internal static Diagnostic ConflictingActions(int line, int column, string later, string earlier) =>
		Create(DiagnosticCodes.TX0216, DiagnosticSeverity.Error, "'" + later + "' conflicts with '" + earlier + "': a rule has at most one record action (emit, reset, reset-all) and at most one flow action (fall-through, goto, stop, finish, abort).", line, column);

	/// <summary>
	/// Creates the diagnostic for abort combined with another action.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <returns>The <c>TX0217</c> diagnostic.</returns>
	internal static Diagnostic AbortCombined(int line, int column) =>
		Create(DiagnosticCodes.TX0217, DiagnosticSeverity.Error, "abort cannot be combined with other actions.", line, column);

	/// <summary>
	/// Creates the diagnostic for a rule beyond the rule limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0218</c> diagnostic.</returns>
	internal static Diagnostic TooManyRules(int line, int column, int limit) =>
		Create(DiagnosticCodes.TX0218, DiagnosticSeverity.Error, "More than " + Format(limit) + " rules are declared.", line, column);

	/// <summary>
	/// Creates the diagnostic for a rule beyond the per-state rule limit.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="state">The value that fills the placeholder of the message.</param>
	/// <param name="limit">The value that fills the placeholder of the message.</param>
	/// <returns>The <c>TX0219</c> diagnostic.</returns>
	internal static Diagnostic TooManyRulesInState(int line, int column, string state, int limit) =>
		Create(DiagnosticCodes.TX0219, DiagnosticSeverity.Error, "State '" + TextCutter.Cut(state) + "' has more than " + Format(limit) + " rules.", line, column);

	/// <summary>
	/// Creates the diagnostic for a goto target that is not a declared state.
	/// </summary>
	/// <param name="line">The 1-based line of the template.</param>
	/// <param name="column">The 1-based column.</param>
	/// <param name="name">The value that fills the placeholder of the message.</param>
	/// <param name="suggestion">The state that was probably meant, or <see langword="null"/> for none.</param>
	/// <returns>The <c>TX0220</c> diagnostic.</returns>
	internal static Diagnostic UnknownState(int line, int column, string name, string? suggestion) =>
		Create(DiagnosticCodes.TX0220, DiagnosticSeverity.Error, "State '" + TextCutter.Cut(name) + "' is not declared." + DidYouMean(suggestion), line, column);
}
