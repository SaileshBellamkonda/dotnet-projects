// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Drivers;

/// <summary>
/// How a platform's terminal behaves: the pseudo-terminal the SSH shell asks for, the key that ends a line, and what is done to the text it prints.
/// </summary>
/// <remarks>
/// <para>
/// The defaults are those of a generic network CLI: a <c>vt100</c> terminal of 511 columns and 1000 rows, a line feed for the Enter key, no cleaning of the text, and
/// <c>Ctrl-C</c> as the interrupt. The pseudo-terminal dimensions are the size the shell channel is opened with, so a platform that wraps at the width can be given a wider terminal, and one that pages
/// by height a taller one. The Telnet transport sends its own line terminator for the Enter key and ignores <see cref="EnterSequence"/> where the protocol demands one.
/// </para>
/// </remarks>
public sealed record TerminalSpec
{
	/// <summary>Gets the terminal type requested from the device.</summary>
	/// <value><c>vt100</c> by default.</value>
	public string TermType { get; init; } = "vt100";

	/// <summary>Gets the width of the pseudo-terminal in columns.</summary>
	/// <value>A number from 1 to 65535; 511 by default.</value>
	public int PtyColumns { get; init; } = 511;

	/// <summary>Gets the height of the pseudo-terminal in rows.</summary>
	/// <value>A number from 1 to 65535; 1000 by default.</value>
	public int PtyRows { get; init; } = 1000;

	/// <summary>Gets the sequence written for the Enter key.</summary>
	/// <value>One or two carriage returns or line feeds (<see cref="EnterSequenceText"/>); <c>\n</c> by default.</value>
	public string EnterSequence { get; init; } = "\n";

	/// <summary>Gets whether ANSI escape sequences and cursor-position requests are removed from everything the device prints.</summary>
	/// <value><see langword="false"/> by default. Set for platforms that redraw their prompt with cursor movements (Nokia SR Linux, Linux shells).</value>
	public bool RemovesEscapeSequences { get; init; }

	/// <summary>Gets the regular expression whose matches are removed from what the device prints before the escape sequences are removed.</summary>
	/// <value>
	/// <see langword="null"/> (the default) removes nothing of its own. Otherwise a .NET regular expression that does not match the empty string; it needs <see cref="RemovesEscapeSequences"/> and applies while the escape
	/// sequences are removed. It is for text that is noise only together with a sequence that follows it, which can no longer be told once the sequences are gone.
	/// </value>
	/// <remarks>The expression is applied to each piece of output as it arrives, so a match that is split between two pieces stays.</remarks>
	public string? PreStripPattern { get; init; }

	/// <summary>Gets the regular expression that recognizes the line ends of a platform whose devices send sequences the engine does not know.</summary>
	/// <value>
	/// <see langword="null"/> (the default) keeps the line end built into the engine: a line feed with every carriage return directly before it. Otherwise a .NET regular expression that matches
	/// <c>\r\n</c> and never the empty string. Each match is replaced by one line separator, and so is every carriage return that no match used. Cisco NX-OS is the case for a pattern: a 9K switch ends some lines with <c>\r\r\n\r</c>,
	/// which the built-in line ends read as a line end followed by a lone carriage return (so a blank line follows every such line), and the platform counts <c>\n\r</c> as two line ends.
	/// </value>
	public string? LinefeedPattern { get; init; }

	/// <summary>Gets the sequence written to interrupt a command that is running on the device.</summary>
	/// <value>A non-empty string; <c>Ctrl-C</c> (<c>\u0003</c>) by default.</value>
	public string InterruptSequence { get; init; } = "\u0003";

	/// <summary>Gets the options that are appended to the name of the account when the session logs in.</summary>
	/// <value>
	/// <see langword="null"/> (the default) sends the name as it was configured. Otherwise a string that starts with <c>+</c> and holds no white space, for example <c>+ct512w1000h</c>. MikroTik RouterOS reads the options after the plus sign
	/// of the login name (no colours, no terminal detection, 512 columns, 1000 rows) because it ignores the size of the pseudo-terminal.
	/// </value>
	/// <remarks>The session factory appends the suffix to the name of the account unless that name already holds a plus sign: the caller then chose the options. It applies to the connection that opens a shell only.</remarks>
	public string? LoginNameSuffix { get; init; }

	/// <summary>Gets the command that ends the session on the device.</summary>
	/// <value>A single line without control characters, or the empty string for a platform that is left by closing the connection. <c>exit</c> by default.</value>
	/// <remarks>The session writes it as the last thing it does when it closes while the state of the shell is known.</remarks>
	public string LogoutCommand { get; init; } = "exit";

	/// <summary>Adds every problem with this part of the descriptor to a list.</summary>
	/// <param name="path">The path of this part.</param>
	/// <param name="violations">The list.</param>
	internal void Validate(string path, List<PlatformViolation> violations)
	{
		if (string.IsNullOrWhiteSpace(TermType) || TermType.Any(char.IsWhiteSpace) || DescriptorChecks.HasControlCharacter(TermType))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(TermType)}", "The terminal type must be a non-empty word without white space.");
		}

		if (PtyColumns is < 1 or > DescriptorChecks.MAX_TERMINAL_DIMENSION)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(PtyColumns)}", $"The width must be between 1 and {DescriptorChecks.MAX_TERMINAL_DIMENSION}.");
		}

		if (PtyRows is < 1 or > DescriptorChecks.MAX_TERMINAL_DIMENSION)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(PtyRows)}", $"The height must be between 1 and {DescriptorChecks.MAX_TERMINAL_DIMENSION}.");
		}

		DescriptorChecks.Pattern(violations, $"{path}.{nameof(PreStripPattern)}", PreStripPattern, RegexOptions.None, required: false);
		if (PreStripPattern is not null && !RemovesEscapeSequences)
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(PreStripPattern)}", "An expression that is applied before the escape sequences are removed needs their removal.");
		}

		if (LinefeedPattern is not null)
		{
			int before = violations.Count;
			DescriptorChecks.Pattern(violations, $"{path}.{nameof(LinefeedPattern)}", LinefeedPattern, RegexOptions.None);
			if (violations.Count == before && !EndsALine(LinefeedPattern))
			{
				DescriptorChecks.Add(violations, $"{path}.{nameof(LinefeedPattern)}", "The expression must match the plain line end (a carriage return and a line feed), or an ordinary line would keep it.");
			}
		}

		if (string.IsNullOrEmpty(EnterSequence))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(EnterSequence)}", EnterSequenceText.EMPTY_MESSAGE);
		}
		else if (!EnterSequenceText.IsCharacters(EnterSequence))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(EnterSequence)}", EnterSequenceText.CHARACTERS_MESSAGE);
		}

		if (string.IsNullOrEmpty(InterruptSequence))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(InterruptSequence)}", "The interrupt sequence must not be empty.");
		}

		if (LoginNameSuffix is not null && (!LoginNameSuffix.StartsWith('+') || LoginNameSuffix.Any(char.IsWhiteSpace) || DescriptorChecks.HasControlCharacter(LoginNameSuffix)))
		{
			DescriptorChecks.Add(violations, $"{path}.{nameof(LoginNameSuffix)}", "The login name suffix must start with a plus sign and hold no white space.");
		}

		DescriptorChecks.Command(violations, $"{path}.{nameof(LogoutCommand)}", LogoutCommand, required: false);
	}

	// A pattern that leaves the plain line end alone would keep it in every line of every reply; the pattern has already been compiled and checked once, so a failure here means it is too slow.
	private static bool EndsALine(string pattern)
	{
		try
		{
			Match match = new Regex(pattern, RegexOptions.None, TimeSpan.FromSeconds(1)).Match("\r\n");
			return match is { Success: true, Index: 0, Length: 2 };
		}
		catch (RegexMatchTimeoutException)
		{
			return false;
		}
	}
}
