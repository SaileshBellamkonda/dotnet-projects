// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The texts with which a device says, before its first prompt, that the password of the account has expired and that it waits for a new one: the one place where they are listed.
/// </summary>
/// <remarks>
/// <para>
/// A server that accepts an expired password runs the program that changes it in place of the shell. The session then never sees a prompt, and without a marker the open would wait for the whole
/// preparation timeout and fail as a (retriable) read timeout although waiting cannot help. The session reads its first output with these patterns in sight (<see cref="SessionContext.ScansForExpiredPassword"/>)
/// and ends the open at once with a <see cref="DeviceAuthenticationException"/>. Nothing is typed in answer: the open writes only the Enter key it always writes before it reads, and never a secret.
/// </para>
/// <para>
/// <b>The prompt wins.</b> Every marker is anchored to the end of the text: it matches only when the last thing the device printed is an unfinished line that asks for a password, which is where a
/// device that waits for the old or the new password stops. The question ends in a colon, except that of MikroTik RouterOS (<c>new password&gt; </c>), which counts only after the heading of its forced change. A banner that talks about a password change and is followed by a prompt (in the same chunk or in a later one) does not match, because the
/// text does not end in the question when the prompt is there, and the read ends at the prompt as usual; a chunk that happens to end in such a question with the prompt still to come cannot be told from a device that
/// waits, and fails the open. The scan ends with the first read that ends at a prompt, so a command that prints these words later is plain output.
/// </para>
/// <para>
/// The wording that only states the expiry (<c>password has expired</c>, <c>required to change your password</c>) is never a marker on its own: a device may print it and then show its prompt. It counts only in
/// front of a question about a password, which every program that changes a password prints next. A bare <c>Password:</c> is not a marker either: a login asks exactly that before its first prompt.
/// </para>
/// <para>
/// The patterns are evaluated case-insensitively, one line at a time, with the linear-time engine of the pattern cache. They are refusals, so the read that finds one ends without a settle time.
/// </para>
/// </remarks>
internal static class ExpiredPasswordMarkers
{
	/// <summary>The message of the exception the open fails with: fixed text that never quotes the device.</summary>
	internal const string MESSAGE = "The device asked for a new password during login: the password of the account has expired. Nothing was typed in answer. Reset the password out of band.";

	private const RegexOptions OPTIONS = RegexOptions.IgnoreCase | RegexOptions.Multiline;

	// The pattern of each marker in a Role=Refusal read pattern. The order does not matter: the pattern that starts first wins, and every marker ends the read the same way.
	private static readonly ReadPattern[] _patterns =
	[
		// 1. The question for the old password: "Current password:", "(current) UNIX password:", "Old password:", "Enter your current password:". It is the first question of every program that changes a password.
		Refusal(@"^[^\r\n]*\b(?:current|old|existing)\b[^\r\n]*\bpassword\b[^\r\n]*:[ \t]*\z"),

		// 2. The question for the new password: "New password:", "Enter new UNIX password:", "Retype new password:", "Re-enter new password:", "Confirm password:".
		Refusal(@"^[^\r\n]*\b(?:new|retype|re-enter|reenter|confirm)\b[^\r\n]*\bpassword\b[^\r\n]*:[ \t]*\z"),

		// 3. The line with which the program that changes a password starts ("Changing password for nt."), followed by whatever unfinished line it asks with: "Password:", "Enter login password:".
		Refusal(@"^[ \t]*changing[ \t]+(?:the[ \t]+)?password[ \t]+for\b[^\r\n]*\r?\n[^\r\n]*:[ \t]*\z"),

		// 4. A statement that the password has expired or must be changed ("Your password has expired", "You are required to change your password immediately", "You must change your password now",
		// "Password change required"), followed by an unfinished line that asks for a password. The statement alone is not enough: a device may print it and then show its prompt.
		Refusal(@"\b(?:password[ \t]+(?:has[ \t]+|is[ \t]+|was[ \t]+)?expired|(?:required|forced)[ \t]+to[ \t]+change[ \t]+(?:your|the)[ \t]+password|must[ \t]+change[ \t]+(?:your|the)[ \t]+password|password[ \t]+change[ \t]+(?:is[ \t]+)?required)\b[\s\S]*?\bpassword\b[^\r\n]*:[ \t]*\z"),

		// 5. The forced password change of MikroTik RouterOS: the heading "Change your password (Ctrl-C to skip)", then the input line "new password>". Both are needed: the heading alone is followed by the prompt
		// in a banner, and the input line alone could be the end of any text.
		Refusal(@"\bchange[ \t]+your[ \t]+password[ \t]+\(ctrl-c[ \t]+to[ \t]+skip\)[\s\S]*?\bnew[ \t]+password>[ \t]*\z"),
	];

	// Built once, when the class is first used (the first scanning read of the process), and shared by every session. The set is fixed and immutable (a Regex does not change and is safe to use from several threads),
	// so it is no mutable static state and cannot grow from device or caller input. Building the five (linear-time engine, case folding, word boundaries) takes tens of milliseconds, which every open would
	// otherwise pay again: the cache of a session is per session, and is seeded with these instead.
	private static readonly Regex[] _expressions = [.. _patterns.Select(static pattern => PatternCache.Build(pattern.Pattern, pattern.Options))];

	/// <summary>Gets the patterns, in the form in which a read takes them.</summary>
	/// <value>One <see cref="ReadPatternRole.Refusal"/> pattern per marker.</value>
	internal static IReadOnlyList<ReadPattern> Patterns => _patterns;

	/// <summary>Gives the pattern cache of a session the shared expressions of the markers, so that the session does not build them.</summary>
	/// <param name="cache">The cache of the session.</param>
	/// <remarks>The first call of the process builds the expressions; every later call only adds them to the cache.</remarks>
	internal static void Seed(PatternCache cache)
	{
		ArgumentNullException.ThrowIfNull(cache);

		for (int index = 0; index < _expressions.Length; index++)
		{
			cache.Add(_patterns[index].Pattern, _patterns[index].Options, _expressions[index]);
		}
	}

	/// <summary>Determines whether a pattern that ended a read is one of the markers.</summary>
	/// <param name="pattern">The pattern the read matched.</param>
	/// <returns><see langword="true"/> when it is an instance of <see cref="Patterns"/>; a refusal pattern of a driver is not.</returns>
	internal static bool IsMarker(ReadPattern pattern) => Array.Exists(_patterns, candidate => ReferenceEquals(candidate, pattern));

	/// <summary>Creates the exception for an open that ended at a marker.</summary>
	/// <returns>The exception, not yet thrown. Its message is fixed text; the text of the device stays in the transcript of the session.</returns>
	internal static DeviceAuthenticationException Failure() => new(MESSAGE);

	private static ReadPattern Refusal(string pattern) => new() { Pattern = pattern, Options = OPTIONS, Role = ReadPatternRole.Refusal };
}
