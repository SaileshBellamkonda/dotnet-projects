// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// The deny and allow patterns of the reference command policy that <see cref="GovernanceBuilderExtensions.AddCommandPolicy(IGovernanceBuilder, Action{CommandPolicyOptions})"/> registers.
/// </summary>
/// <remarks>
/// <para>
/// <b>Semantics.</b> Each command of a request is judged on its own, and one command that fails denies the whole request before anything is sent. A command is <b>denied</b> when it matches any pattern of
/// <see cref="DenyPatterns"/> (code <c>policy.denied</c>). Otherwise, when <see cref="AllowPatterns"/> is empty every command is allowed (<b>deny-list mode</b>); when it holds at least one pattern, a command is allowed only
/// if it matches one of them, and any other is denied (code <c>policy.not-allowed</c>, <b>allow-list mode</b>). <b>Deny wins over allow</b>: a command that matches both lists is denied.
/// </para>
/// <para>
/// <b>Matching.</b> A pattern is a regular expression that is <b>searched for anywhere</b> in the command (<see cref="Regex.IsMatch(ReadOnlySpan{char})"/>), so anchor it with <c>^</c> and <c>$</c> to match the whole command
/// (<c>^show </c> allows the commands that start with <c>show </c>; the unanchored <c>show</c> would allow <c>configure terminal ; show</c> and the like). White space around the command (spaces and tabs) is trimmed before the
/// patterns see it, so a leading blank cannot slip a command past an anchored pattern. Matching ignores case unless <see cref="IgnoreCase"/> is <see langword="false"/>, using the invariant culture.
/// </para>
/// <para>
/// <b>Linear time, by construction.</b> The patterns run on the linear-time engine (<see cref="RegexOptions.NonBacktracking"/>): a crafted command cannot make a pattern run long. A pattern that the engine cannot run (a
/// lookaround, a back reference, an atomic group, a conditional) is refused, and there is no fallback to the backtracking engine.
/// </para>
/// <para>
/// <b>Checked when added.</b> The lists are read and the patterns are compiled when <c>AddCommandPolicy</c> runs; a pattern that is null, empty or white space, has more than 1024 characters, is not a regular expression, or is not
/// runnable on the linear-time engine is refused with an <see cref="ArgumentException"/> whose message is fixed text that never repeats the pattern (a pattern can name a host or a secret), and nothing is registered. A change
/// to the lists after that changes nothing.
/// </para>
/// </remarks>
public sealed class CommandPolicyOptions
{
	/// <summary>Gets the patterns of the commands that are denied.</summary>
	/// <value>A list of patterns, empty by default; never <see langword="null"/>. A command that matches any of them is denied, whatever <see cref="AllowPatterns"/> holds.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append patterns.")]
	public List<string> DenyPatterns { get; } = [];

	/// <summary>Gets the patterns of the commands that are allowed.</summary>
	/// <value>A list of patterns, empty by default (every command that is not denied is allowed); never <see langword="null"/>. With at least one pattern, only a command that matches one of them is allowed.</value>
	[SuppressMessage("Design", "CA1002:Do not expose generic lists", Justification = "Options classes expose a mutable list so configuration binding and callers can append patterns.")]
	public List<string> AllowPatterns { get; } = [];

	/// <summary>Gets or sets whether the patterns ignore case.</summary>
	/// <value><see langword="true"/> (the default) to match without regard to case, for both lists; <see langword="false"/> to match case-sensitively.</value>
	public bool IgnoreCase { get; set; } = true;
}
