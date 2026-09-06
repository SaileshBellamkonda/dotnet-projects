// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <content>
/// Which lines of a configuration set have their echo checked, and from which line on the set is sent without that check.
/// </content>
public sealed partial class DeviceSession
{
	// A banner command (the Cisco IOS banner motd command reference) is followed by lines of banner text rather than by commands, so from such a line on the echo of a line is not waited for.
	private const string BANNER_LINE_PREFIX = "banner ";

	/// <summary>Counts the lines at the start of a configuration set whose echo is checked.</summary>
	/// <param name="commands">The lines of the set, as the caller supplied them.</param>
	/// <param name="options">The options of the send; <see cref="ConfigOptions.EchoBypassPattern"/> says which line switches the check off.</param>
	/// <param name="verifyEcho">Whether the check is wanted before the lines are looked at: the connection-wide setting when there is one, otherwise <see cref="ConfigOptions.VerifyCommandEcho"/>.</param>
	/// <returns>
	/// Zero when the check is not wanted. Otherwise the index of the first line that matches the bypass rule (that line and every line behind it go without the check), or the number of lines when no line
	/// matches.
	/// </returns>
	/// <exception cref="DeviceReadException">The bypass pattern of the options is not a valid regular expression, or it took too long to evaluate on a line. The message does not quote the pattern or the line.</exception>
	/// <remarks>
	/// <para>
	/// Without a pattern of its own the rule is <see cref="IsBannerLine"/>. A pattern in <see cref="ConfigOptions.EchoBypassPattern"/> replaces that rule and is searched anywhere in each line, case-sensitively unless it
	/// says otherwise; an empty pattern means no line ever switches the check off. The lines are tested as supplied, before trailing white space is removed and before the Enter key is added, and all of
	/// that happens before the first line is written. A pattern is compiled even when the check is not wanted in the first place; the lines are not looked at then.
	/// </para>
	/// </remarks>
	private int EchoCheckedLines(IReadOnlyList<string> commands, ConfigOptions options, bool verifyEcho)
	{
		// Compiled first, so that a pattern which is not valid is reported the same way whether or not the check is wanted.
		Regex? custom = options.EchoBypassPattern is { Length: > 0 } pattern ? _context.Patterns.Get(pattern, RegexOptions.None) : null;
		if (!verifyEcho)
		{
			return 0;
		}

		if (options.EchoBypassPattern is { Length: 0 })
		{
			return commands.Count;
		}

		for (int index = 0; index < commands.Count; index++)
		{
			if (custom is null ? IsBannerLine(commands[index]) : MatchesBypassPattern(custom, commands[index]))
			{
				return index;
			}
		}

		return commands.Count;
	}

	/// <summary>Gets whether a line is the first line of a banner entry.</summary>
	/// <param name="command">The line as the caller supplied it.</param>
	/// <returns><see langword="true"/> when the line starts with the word <c>banner</c> followed by one space character; the case matters, and white space in front of the word or a tab after it does not count.</returns>
	private static bool IsBannerLine(string command) => command.StartsWith(BANNER_LINE_PREFIX, StringComparison.Ordinal);

	/// <summary>Gets whether a bypass pattern is found in a line.</summary>
	/// <param name="pattern">The expression built from <see cref="ConfigOptions.EchoBypassPattern"/>.</param>
	/// <param name="command">The line as the caller supplied it.</param>
	/// <returns><see langword="true"/> when the pattern matches anywhere in the line.</returns>
	/// <exception cref="DeviceReadException">The evaluation ran out of time. The failure is not chained, because the timeout carries the pattern and the line, and a line can hold a secret.</exception>
	private static bool MatchesBypassPattern(Regex pattern, string command)
	{
		try
		{
			return pattern.IsMatch(command);
		}
		catch (RegexMatchTimeoutException)
		{
			throw new DeviceReadException("The pattern that selects the configuration lines sent without an echo check took too long to evaluate.");
		}
	}
}
