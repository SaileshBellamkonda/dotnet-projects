// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// A line that carries a secret the built-in rules do not know, which a plugin asks the redaction of a device text to mask.
/// </summary>
/// <param name="Pattern">
/// The .NET regular expression that is matched against one line, with the rules of <see cref="NetTillerOptions.SecretLinePatterns"/>: a pattern with a named group <c>secret</c> masks only that group, otherwise the whole
/// line is masked. The line is the one that the built-in rules and the stateful rules left, without its terminator but with its trailing white space, so end a pattern that is anchored at the end of the line with <c>\s*$</c>, and do not
/// require a form of a value that a built-in rule masks first. It has at most 1024 characters and must be a valid regular expression; a pattern that is not is refused when the rule is added, never skipped.
/// </param>
/// <param name="Evidence">One sentence saying what the device prints and why it is a secret; free text for the people who maintain the rule, never read by the code.</param>
/// <remarks>
/// <para>
/// Add the rule with <see cref="ConfigBuilderExtensions.AddSecretLineRule"/>. A rule made from a pattern is compiled with the options <see cref="RegexOptions.CultureInvariant"/> and a match timeout of 500 milliseconds. A rule made from a
/// compiled expression (<see cref="SecretLineRule(Regex, string?)"/>), for instance one that <c>[GeneratedRegex]</c>
/// makes, is matched with that very instance, so its options and its match timeout apply and nothing is compiled again.
/// Such an expression needs a match timeout, and one that runs on the linear-time engine or matches from the right is
/// refused when the rule is added.
/// </para>
/// <para>
/// The rules are values: a rule made from a pattern is the same rule as another made from the same pattern, and a rule made from an expression is the same rule as another made from an expression with the same pattern and the same
/// options, whatever their evidence and their timeouts. A rule made from a pattern and a rule made from an expression are two rules.
/// </para>
/// </remarks>
public sealed record SecretLineRule(string Pattern, string? Evidence = null)
{
	/// <summary>Initializes a new instance of the <see cref="SecretLineRule"/> record from a compiled expression, whose options and match timeout the redaction applies.</summary>
	/// <param name="expression">The expression that is matched against one line, with the same meaning as a pattern: a
	/// group named <c>secret</c> is the part that is masked, otherwise the whole line is. It needs a match timeout; one
	/// that runs on the linear-time engine (<see cref="RegexOptions.NonBacktracking"/>), which reports only the last
	/// capture of a group that repeats, and one that matches from the right are refused when the rule is added.</param>
	/// <param name="evidence">One sentence saying what the device prints and why it is a secret.</param>
	/// <exception cref="ArgumentNullException"><paramref name="expression"/> is <see langword="null"/>.</exception>
	public SecretLineRule(Regex expression, string? evidence = null)
		: this(PatternOf(expression), evidence) => Expression = expression;

	/// <summary>Gets the pattern of the rule.</summary>
	/// <value>The pattern; of a rule made from an expression, the pattern of the expression.</value>
	public string Pattern { get; } = Pattern;

	/// <summary>Gets the compiled expression of the rule.</summary>
	/// <value>The expression that the rule was made with, or <see langword="null"/> for a rule made from a pattern.</value>
	public Regex? Expression { get; }

	private static string PatternOf(Regex expression)
	{
		ArgumentNullException.ThrowIfNull(expression);

		return expression.ToString();
	}
}
