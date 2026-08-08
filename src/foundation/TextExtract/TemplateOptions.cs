// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.TextExtract;

/// <summary>
/// The options that apply while a template is read.
/// </summary>
/// <remarks>
/// <para>
/// A <see langword="null"/> options argument means <see cref="Default"/>. The match timeout belongs to the template: it
/// is fixed when the template is read and applies to the extractor of every rule, so a caller that needs two budgets for
/// one template reads it twice.
/// </para>
/// <para>
/// <see cref="RequireScreens"/> and <see cref="RejectBacktrackingRisk"/> make reading refuse templates that it accepts by
/// default; neither changes the format version of a template or what a template that is accepted means. Neither they nor
/// the limits make reading or extracting a sandbox.
/// </para>
/// </remarks>
/// <seealso cref="TemplateLimits"/>
public sealed record TemplateOptions
{
	/// <summary>
	/// Gets the options with all defaults.
	/// </summary>
	/// <value>
	/// A shared instance with the default limits and the default match timeout, and with <see cref="RequireScreens"/> and
	/// <see cref="RejectBacktrackingRisk"/> <see langword="false"/>.
	/// </value>
	public static TemplateOptions Default { get; } = new();

	/// <summary>
	/// Gets the size limits that apply while the template is read.
	/// </summary>
	/// <value>The limits; <see cref="TemplateLimits.Default"/> by default.</value>
	public TemplateLimits Limits { get; init; } = TemplateLimits.Default;

	/// <summary>
	/// Gets the longest time a single regular-expression match may take.
	/// </summary>
	/// <value>
	/// A time span greater than zero and at most 2,147,483,646 milliseconds; fractions of a millisecond are accepted and
	/// <see cref="Timeout.InfiniteTimeSpan"/> is not. Two seconds by default.
	/// </value>
	public TimeSpan MatchTimeout { get; init; } = TimeSpan.FromSeconds(2);

	/// <summary>
	/// Gets a value indicating whether a rule without a screen is an error of reading.
	/// </summary>
	/// <value><see langword="true"/> to reject such a rule with <c>TX0311</c>; <see langword="false"/> by default.</value>
	/// <remarks>
	/// <para>
	/// The screen of a rule is the regular expression that the non-backtracking engine runs to reject a line in time linear
	/// in the line. With this option, reading builds the screen of every rule at once, instead of the first time a line is
	/// tested against the rule, and a rule that gets none is an error: its pattern uses a construct the non-backtracking
	/// engine does not support, or the platform refuses to build the screen, for example because the automaton would be too
	/// large. The option is not a sandbox: the backtracking engine still runs on every line that a screen accepts, and the
	/// option says nothing about the time that takes.
	/// </para>
	/// </remarks>
	public bool RequireScreens { get; init; }

	/// <summary>
	/// Gets a value indicating whether a rule whose pattern may backtrack catastrophically is an error of reading.
	/// </summary>
	/// <value><see langword="true"/> to reject such a rule with <c>TX0312</c>; <see langword="false"/> by default.</value>
	/// <remarks>
	/// <para>
	/// The check is the one behind the finding <c>TX0604</c> of <see cref="TemplateLinter"/>, made on the expanded pattern
	/// of the rule, and a risk that it finds is given as the same reason. The option also fails closed: a rule whose pattern
	/// the check cannot examine in full is rejected, with a reason of its own, although the linter reports nothing for it.
	/// Such patterns are, among others, those with:
	/// </para>
	/// <list type="bullet">
	/// <item><description>a Unicode property or category, a control-character escape, a conditional group or the option that ignores white space;</description></item>
	/// <item><description>a subtracted character class, or <c>[:</c> inside a character class;</description></item>
	/// <item><description>a quantifier, <c>?</c> and one with a greatest number included, inside a look-around or an atomic group, or after a comment;</description></item>
	/// <item><description>inside a group that repeats without a greatest number, an atomic group that itself repeats without one;</description></item>
	/// <item><description>a group that repeats without a greatest number, or a group inside one, with more alternatives than the check compares;</description></item>
	/// <item><description>deeper nesting or more elements than the check reads; each reference to a fragment adds a group, so a long chain of fragments that refer to each other reaches that depth.</description></item>
	/// </list>
	/// <para>
	/// The check is still a heuristic over the shape of the pattern, so a template that is read with this option is not
	/// proven safe. Among what the option does not catch:
	/// </para>
	/// <list type="bullet">
	/// <item><description>a repetition with a greatest number around or inside another repetition, as in <c>(a+){20}</c> or <c>(a{1,2})+x</c>;</description></item>
	/// <item><description>repetitions or alternatives that follow each other outside a repeated group, as in <c>\d*\d*\d*x</c> or <c>(?:a|a)(?:a|a)x</c>;</description></item>
	/// <item><description>alternatives of a repeated group that overlap beyond a group in one of them, as in <c>(?:(?:a)|a)+x</c> or between two field references;</description></item>
	/// <item><description>alternatives that overlap only when their repetitions match a different number of times, as in <c>(?:\d+x|\d\d+x)+y</c>;</description></item>
	/// <item><description>a repeated group followed only by a group that can match the empty text, even one with an anchor or a look-around that can fail, as in <c>(a+)+(?:$)</c>;</description></item>
	/// <item><description>ranges of characters above ASCII, which the check tells apart only coarsely and can take to hold no character.</description></item>
	/// </list>
	/// <para>
	/// The option is not a sandbox: <see cref="MatchTimeout"/> is still what bounds a match.
	/// </para>
	/// </remarks>
	public bool RejectBacktrackingRisk { get; init; }

	/// <summary>
	/// Throws when a limit or the timeout is outside its valid range.
	/// </summary>
	/// <exception cref="ArgumentNullException">Thrown when <see cref="Limits"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown, naming the property, when a value is out of range.</exception>
	internal void Validate()
	{
		ArgumentNullException.ThrowIfNull(Limits);

		Limits.Validate();
		OptionValidation.ThrowIfInvalidTimeout(MatchTimeout, nameof(MatchTimeout));
	}
}
