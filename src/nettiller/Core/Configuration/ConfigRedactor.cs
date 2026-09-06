// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Masks secret material (passwords, keys, community strings, tokens) in device configuration text.
/// </summary>
/// <remarks>
/// <para>
/// Redaction is line based and keeps the number of lines unchanged: the command prefix of a secret-bearing line is kept
/// and only the secret value is replaced by <see cref="MASK"/> (<c>enable secret 5 &lt;redacted&gt;</c>), so redacted
/// text still diffs and reads like the original. Private key blocks (<c>-----BEGIN ... PRIVATE KEY-----</c>) keep their
/// BEGIN and END lines and every body line is replaced by <see cref="MASK"/>. The result is idempotent:
/// redacting redacted text returns it unchanged. This holds for the lines that grow past the scan limit as well: the mask can be longer than a
/// short secret, so a line of up to 4096 characters whose redacted form is longer than that, and that mentions a secret-like word, is masked entirely
/// by the first redaction (the rule for over-long lines below), not by a second one.
/// </para>
/// <para>
/// Built-in rules cover Cisco IOS, IOS XE, IOS XR, NX-OS and ASA, Arista EOS, Junos, PAN-OS, FortiOS, Huawei VRP, and
/// VyOS (see <c>BuiltInRedactionRules</c> for the exact list); callers add their own with
/// <see cref="NetTillerOptions.SecretLinePatterns"/>. An extra pattern that has a named group <c>secret</c> masks only that
/// group; otherwise the whole line is masked, keeping its indentation. The design fails closed: a line on which a
/// pattern exceeds its match timeout, a line that the rules keep changing after four passes, any line longer than 4096
/// characters that mentions a secret-like word (as it is, or once its secrets are masked), is masked entirely; an extra pattern that is not a valid regular
/// expression throws instead of being skipped; an unterminated private key block is masked to the end of the text. The
/// rules over-redact on purpose: the redacted text is for display, and drift detection uses <see cref="ConfigHash"/> of
/// the unredacted text.
/// </para>
/// <para>
/// A value that is a run of eight or more asterisks is left as it is: it is the mask that the device printed itself (VyOS prints sixteen for <c>password</c>, <c>key</c> and
/// <c>encrypted-password</c> in <c>show configuration</c>), so replacing it would change a line that holds no secret. A shorter run of asterisks is still masked, because it can be a
/// short password.
/// </para>
/// <para>
/// <b>The built-in rules are always applied</b>: no verb and no option takes one out. <see cref="Redact(string, IEnumerable{string})"/> is the redaction of a text that belongs to no container (a fixture, a script, an offline check): the built-in rules and the patterns
/// that the call passes. It does not see the rules that a package or the host added to a container (<see cref="ConfigBuilderExtensions.AddSecretLineRule"/>, <see cref="ConfigBuilderExtensions.AddStatefulSecretLineRule"/>), and neither does <c>SecretMasker</c>.
/// </para>
/// <para>
/// <b>Command output.</b> A container that sets <see cref="NetTillerOptions.RedactCommandOutput"/> redacts the device text that its sessions hand to their callers with the same rules.
/// </para>
/// <para>
/// <b>Rules that are added.</b> The added rules run after the built-in rules, on the line as those left it: the stateful rules first, then the line patterns (the patterns of the call or of the host first, then the secret-line rules of the container). A stateful rule can only
/// mask: when what it returns is not the line it was given with one or more non-empty spans replaced by
/// <see cref="MASK"/> (a span that holds a whole mask must be that mask; a part of a mask counts as ordinary text), the
/// whole line is masked. A line longer than 4096 characters is not rewritten by the
/// rules, but it is shown to the added ones: when one of them would change it, or exceeds its match timeout, the whole line is masked.
/// </para>
/// <para>
/// <b>Terminal control characters.</b> An escape sequence, a backspace or a carriage return can split a keyword that a reader still sees, and a mask can swallow one. A text that holds such a character is also read as it was given, with the sequences and
/// control characters taken out, with each backspace taking away the character in front of it, and as a terminal would show it; a line in which one of these forms shows something to mask, or whose sequences and control characters masking changed, is
/// masked whole. A character or sequence that can move the cursor, or remove, overwrite or reorder text, can hide what no form shows, so the text that a session hands to its caller while it redacts its output
/// (<see cref="NetTillerOptions.RedactCommandOutput"/>) has a line with one masked whole as well; a tab, a carriage return and the sequences that change only how text looks or how input is read are not such a one. This class, <c>SecretMasker</c> and
/// the configuration snapshots keep such a line unless a form of it shows something to mask or masking changed it, so that a redraw of a terminal that holds no secret is kept as it is.
/// </para>
/// </remarks>
public static class ConfigRedactor
{
	/// <summary>The text that replaces a redacted value.</summary>
	public const string MASK = BuiltInRedactionRules.MASK;

	private const int MAX_SCANNED_LINE_LENGTH = 4096;

	private const int MAX_PASSES = 4;

	private const int MIN_DEVICE_MASK_LENGTH = 8;

	private const int MAX_CACHED_EXTRA_PATTERNS = 512;

	private static readonly SearchValues<char> _digits = SearchValues.Create("0123456789");

	private static readonly Func<string, string>[] _terminalForms = [TerminalForms.Stripped, TerminalForms.Erased, TerminalForms.Overstruck];

	private static readonly TimeSpan _extraPatternTimeout = TimeSpan.FromMilliseconds(500);

	private static readonly ConcurrentDictionary<string, Regex> _extraPatterns = new(StringComparer.Ordinal);

	/// <summary>Masks the secrets in configuration text.</summary>
	/// <param name="text">The configuration text.</param>
	/// <param name="extraPatterns">Additional line patterns, typically <see cref="NetTillerOptions.SecretLinePatterns"/>; <see langword="null"/> for none. Blank entries are ignored.</param>
	/// <returns>The text with secret values replaced by <see cref="MASK"/>; the same instance when nothing needed masking.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when an extra pattern is not a valid regular expression.</exception>
	/// <remarks>Every built-in rule is applied; see the remarks of the type for what a container adds to them.</remarks>
	public static string Redact(string text, IEnumerable<string>? extraPatterns = null)
	{
		ArgumentNullException.ThrowIfNull(text);

		return RedactWith(text, CompileExtras(extraPatterns));
	}

	/// <summary>Masks the secrets in configuration text with the built-in rules and with rules that are compiled already.</summary>
	/// <param name="text">The configuration text.</param>
	/// <param name="extras">The additional line expressions, used as they are, in the order they are applied.</param>
	/// <param name="statefulRules">The stateful secret-line rules, which are applied after the built-in rules and before <paramref name="extras"/>, or <see langword="null"/> for none. A new state is made for each rule at the start of the call.</param>
	/// <param name="builtInStatefulRules">Whether the stateful rules that the redactor carries itself are applied. Only a test that composes them as contributed rules passes <see langword="false"/>.</param>
	/// <param name="maskUnsafeControls">Whether a line with a character or sequence that can rewrite what is shown is masked whole whatever it shows: only for the output that a session hands to its caller.</param>
	/// <returns>The text with secret values replaced by <see cref="MASK"/>; the same instance when nothing needed masking.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> or <paramref name="extras"/> is <see langword="null"/>.</exception>
	internal static string RedactWith(string text, IReadOnlyList<Regex> extras, IReadOnlyList<StatefulSecretLineRule>? statefulRules = null, bool builtInStatefulRules = true, bool maskUnsafeControls = false)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(extras);

		string redacted = RedactLines(text, extras, statefulRules, builtInStatefulRules);
		return MaskHiddenForms(text, redacted, extras, statefulRules, builtInStatefulRules, maskUnsafeControls);
	}

	// A control character can split a keyword that a reader still sees, and a mask can swallow one, so what a reader sees is judged from the text as it was given and not from the redacted one. Each line is read in the forms a reader can see, and a line
	// with control characters is masked whole when a form of it shows something to mask, when masking changed its sequences and control characters, or, with maskUnsafeControls, when it holds one that can rewrite what is shown. A line without them is
	// masked when the forms of the lines around it make the rules see it differently.
	private static string MaskHiddenForms(string given, string redacted, IReadOnlyList<Regex> extras, IReadOnlyList<StatefulSecretLineRule>? statefulRules, bool builtInStatefulRules, bool maskUnsafeControls)
	{
		string[] source = given.Split('\n');
		bool[] controlled = [.. source.Select(static line => TerminalForms.HoldsControls(line))];
		if (!Array.Exists(controlled, static value => value))
		{
			return redacted;
		}

		string[] lines = redacted.Split('\n');

		// The rules keep the number of lines; if they did not, no line could be matched with the one it came from.
		if (lines.Length != source.Length)
		{
			return MASK;
		}

		bool[] hidden = new bool[lines.Length];
		for (int index = 0; index < lines.Length; index++)
		{
			hidden[index] = (maskUnsafeControls && TerminalForms.HoldsUnsafe(source[index])) || !TerminalForms.KeepsControls(source[index], lines[index]);
		}

		foreach (Func<string, string> form in _terminalForms)
		{
			string[] shown = [.. source.Select(form)];
			string[] found = RedactLines(string.Join('\n', shown), extras, statefulRules, builtInStatefulRules).Split('\n');
			for (int index = 0; index < lines.Length; index++)
			{
				hidden[index] |= !string.Equals(found[index], controlled[index] ? shown[index] : form(lines[index]), StringComparison.Ordinal);
			}
		}

		if (!Array.Exists(hidden, static value => value))
		{
			return redacted;
		}

		for (int index = 0; index < lines.Length; index++)
		{
			if (hidden[index])
			{
				lines[index] = lines[index].EndsWith('\r') ? MASK + "\r" : MASK;
			}
		}

		return string.Join('\n', lines);
	}

	private static string RedactLines(string text, IReadOnlyList<Regex> extras, IReadOnlyList<StatefulSecretLineRule>? statefulRules, bool builtInStatefulRules)
	{
		LineState state = new(statefulRules, builtInStatefulRules);
		StringBuilder? builder = null;
		int position = 0;
		while (position < text.Length)
		{
			int lineEnd = text.IndexOf('\n', position);
			int next = lineEnd < 0 ? text.Length : lineEnd + 1;
			int contentEnd = lineEnd < 0 ? text.Length : lineEnd;
			if (lineEnd > position && text[lineEnd - 1] == '\r')
			{
				contentEnd = lineEnd - 1;
			}

			string line = text.Substring(position, contentEnd - position);
			string redacted = RedactLine(line, extras, state);
			if (builder is null && !ReferenceEquals(redacted, line))
			{
				builder = new StringBuilder(text.Length).Append(text, 0, position);
			}

			if (builder is not null)
			{
				builder.Append(redacted).Append(text, contentEnd, next - contentEnd);
			}

			position = next;
		}

		return builder?.ToString() ?? text;
	}

	/// <summary>Compiles extra line patterns, and keeps each in the cache of the redactor.</summary>
	/// <param name="patterns">The patterns; <see langword="null"/> for none. Blank entries are ignored.</param>
	/// <returns>The compiled patterns, in order.</returns>
	/// <exception cref="ArgumentException">A pattern is not a valid regular expression; the message is fixed text and the parser's own message, which quotes the pattern, is chained.</exception>
	internal static Regex[] CompileExtras(IEnumerable<string>? patterns)
	{
		if (patterns is null)
		{
			return [];
		}

		List<Regex> compiled = [];
		foreach (string pattern in patterns)
		{
			if (string.IsNullOrWhiteSpace(pattern))
			{
				continue;
			}

			if (!_extraPatterns.TryGetValue(pattern, out Regex? regex))
			{
				try
				{
					regex = new Regex(pattern, RegexOptions.CultureInvariant, _extraPatternTimeout);
				}
				catch (ArgumentException ex)
				{
					// Never skip an invalid secret pattern: that would silently leak what it was meant to hide.
					throw new ArgumentException("A secret line pattern is not a valid regular expression.", nameof(patterns), ex);
				}

				if (_extraPatterns.Count >= MAX_CACHED_EXTRA_PATTERNS)
				{
					_extraPatterns.Clear();
				}

				_extraPatterns[pattern] = regex;
			}

			compiled.Add(regex);
		}

		return [.. compiled];
	}

	private static string RedactLine(string line, IReadOnlyList<Regex> extras, LineState state)
	{
		if (state.InPrivateKey)
		{
			return RedactPrivateKeyBody(line, state);
		}

		if (IsBlank(line))
		{
			return line;
		}

		int indent = LeadingWhitespace(line);
		if (indent == 0)
		{
			UpdateBlockContext(line, state);
		}

		UpdateTrapTargetContext(line, indent, state);
		foreach (IStatefulSecretLineScan scan in state.Scans)
		{
			scan.Observe(line, indent);
		}

		try
		{
			string? pemResult = TryRedactPrivateKeyStart(line, state);
			if (pemResult is not null)
			{
				// The block is open or closed by now, so masking the whole line of an over-long marker line that an added rule hits keeps the lines that follow as they are.
				return line.Length > MAX_SCANNED_LINE_LENGTH && AddedRulesWouldChange(line, extras, indent, state) ? MaskLine(line, indent) : pemResult;
			}

			if (line.Length > MAX_SCANNED_LINE_LENGTH)
			{
				return MentionsSecretWord(line) || AddedRulesWouldChange(line, extras, indent, state) ? MaskLine(line, indent) : line;
			}

			// Repeat until the line is stable, so that redacting redacted text never changes it (a rule can mask a token that another
			// rule anchors on, which exposes a second secret on the next pass). A line that never settles is masked whole.
			string current = line;
			for (int pass = 0; pass < MAX_PASSES; pass++)
			{
				string? next = ApplyRules(current, extras, indent, state);
				if (next is null)
				{
					// A stateful rule did more than mask: nothing it returned can be trusted, so the line is masked whole.
					return MaskLine(line, indent);
				}

				if (string.Equals(next, current, StringComparison.Ordinal))
				{
					// The mask can be longer than the secret it replaces, so a line below the scan limit can grow past it. A second redaction treats such a line as
					// over-long and masks it whole, so it is masked whole now (fail closed): that keeps the result stable.
					return current.Length > MAX_SCANNED_LINE_LENGTH && MentionsSecretWord(current) ? MaskLine(line, indent) : current;
				}

				current = next;
			}

			return MaskLine(line, indent);
		}
		catch (RegexMatchTimeoutException)
		{
			return MaskLine(line, indent);
		}
	}

	// One pass of every rule over a line; null when a stateful rule did something other than mask, and the line is then masked whole.
	private static string? ApplyRules(string line, IReadOnlyList<Regex> extras, int indent, LineState state)
	{
		string current = line;
		foreach (RedactionRule rule in BuiltInRedactionRules.All)
		{
			current = ApplyRule(rule, current);
		}

		if (state.BuiltInStatefulRules && state.InFortiSnmpCommunity)
		{
			current = ApplyRule(BuiltInRedactionRules.FortiOsSnmpCommunityName, current);
		}

		if (!(state.InKeyChain && IsBareNumericKey(current)))
		{
			current = ApplyRule(BuiltInRedactionRules.IndentedKey, current);
		}

		if (state.BuiltInStatefulRules && state.TrapTargetIndent >= 0 && indent > state.TrapTargetIndent)
		{
			current = ApplyRule(BuiltInRedactionRules.VyosTrapTargetCommunity, current);
		}

		foreach (IStatefulSecretLineScan scan in state.Scans)
		{
			string? next = scan.Redact(current, indent);
			if (!IsMaskOnly(current, next))
			{
				return null;
			}

			current = next!;
		}

		foreach (Regex extra in extras)
		{
			current = ApplyExtra(extra, current, indent);
		}

		return current;
	}

	// Whether a result is the line with zero or more non-empty spans replaced by the mask. A span that holds a whole mask must be that mask (a part of a mask counts as ordinary text). The literal parts of the result are looked up in
	// the line in order, so no text that the line did not hold can be accepted, and an alignment that is not the intended one can only make a line be refused.
	private static bool IsMaskOnly(string line, string? result)
	{
		if (result is null)
		{
			return false;
		}

		if (string.Equals(result, line, StringComparison.Ordinal))
		{
			return true;
		}

		string[] parts = result.Split(MASK);
		if (parts.Length == 1 || !line.StartsWith(parts[0], StringComparison.Ordinal))
		{
			return false;
		}

		int position = parts[0].Length;
		for (int index = 1; index < parts.Length; index++)
		{
			string part = parts[index];
			int start;
			if (index == parts.Length - 1)
			{
				start = line.Length - part.Length;
				if (start <= position || !line.EndsWith(part, StringComparison.Ordinal))
				{
					return false;
				}
			}
			else
			{
				start = position < line.Length ? line.IndexOf(part, position + 1, StringComparison.Ordinal) : -1;
				if (start < 0)
				{
					return false;
				}
			}

			// The span that this mask replaces: it is the mask that the line already held, or text that holds no mask.
			ReadOnlySpan<char> span = line.AsSpan(position, start - position);
			if (span.Contains(MASK, StringComparison.Ordinal) && !span.SequenceEqual(MASK))
			{
				return false;
			}

			position = start + part.Length;
		}

		return true;
	}

	// What an over-long line is asked of the added rules: whether any of them would change it. Asking for a change, not for a match, keeps a line that holds only masks from being masked whole by a second redaction.
	private static bool AddedRulesWouldChange(string line, IReadOnlyList<Regex> extras, int indent, LineState state)
	{
		foreach (IStatefulSecretLineScan scan in state.Scans)
		{
			if (!string.Equals(scan.Redact(line, indent), line, StringComparison.Ordinal))
			{
				return true;
			}
		}

		foreach (Regex extra in extras)
		{
			Match match = extra.Match(line);
			if (!match.Success)
			{
				continue;
			}

			if (extra.GroupNumberFromName("secret") < 0)
			{
				if (!line.AsSpan(LeadingWhitespace(line)).SequenceEqual(MASK))
				{
					return true;
				}

				continue;
			}

			for (; match.Success; match = match.NextMatch())
			{
				foreach (Capture capture in match.Groups["secret"].Captures)
				{
					if (IsMaskable(capture))
					{
						return true;
					}
				}
			}
		}

		return false;
	}

	private static bool IsMaskable(Capture capture) => capture.Length != 0 && !capture.ValueSpan.SequenceEqual(MASK) && !IsDeviceMask(capture.ValueSpan);

	private static string ApplyRule(RedactionRule rule, string line)
	{
		bool gated = false;
		foreach (string gate in rule.Gates)
		{
			if (line.AsSpan().Contains(gate, StringComparison.OrdinalIgnoreCase))
			{
				gated = true;
				break;
			}
		}

		return gated ? ReplaceSecretGroup(rule.Regex, line) : line;
	}

	private static string ApplyExtra(Regex extra, string line, int indent)
	{
		Match match = extra.Match(line);
		if (!match.Success)
		{
			return line;
		}

		if (extra.GroupNumberFromName("secret") < 0)
		{
			int currentIndent = LeadingWhitespace(line);
			return line.AsSpan(currentIndent).SequenceEqual(MASK) ? line : MaskLine(line, Math.Max(indent, currentIndent));
		}

		return ReplaceSecretGroup(extra, line);
	}

	private static string ReplaceSecretGroup(Regex regex, string line)
	{
		Match match = regex.Match(line);
		StringBuilder? builder = null;
		int copied = 0;
		while (match.Success)
		{
			foreach (Capture capture in match.Groups["secret"].Captures)
			{
				if (!IsMaskable(capture))
				{
					continue;
				}

				builder ??= new StringBuilder(line.Length + MASK.Length);
				builder.Append(line, copied, capture.Index - copied).Append(MASK);
				copied = capture.Index + capture.Length;
			}

			match = match.NextMatch();
		}

		return builder is null ? line : builder.Append(line, copied, line.Length - copied).ToString();
	}

	private static string MaskLine(string line, int indent) =>
		line.AsSpan(0, Math.Min(indent, line.Length)).ToString() + MASK;

	private static bool MentionsSecretWord(string line)
	{
		foreach (string word in BuiltInRedactionRules.SecretWords)
		{
			if (line.AsSpan().Contains(word, StringComparison.OrdinalIgnoreCase))
			{
				return true;
			}
		}

		return false;
	}

	private static bool IsBlank(string line) => line.AsSpan().IsWhiteSpace();

	private static int LeadingWhitespace(string line)
	{
		int count = 0;
		while (count < line.Length && char.IsWhiteSpace(line[count]))
		{
			count++;
		}

		return count;
	}

	// The device's own mask (sixteen asterisks in VyOS "show configuration"), not a secret. The minimum length keeps a short password made of asterisks masked.
	private static bool IsDeviceMask(ReadOnlySpan<char> value) => value.Length >= MIN_DEVICE_MASK_LENGTH && value.IndexOfAnyExcept('*') < 0;

	private static bool IsBareNumericKey(string line)
	{
		ReadOnlySpan<char> trimmed = line.AsSpan().Trim();
		if (!trimmed.StartsWith("key ", StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		ReadOnlySpan<char> identifier = trimmed[4..].Trim();
		return !identifier.IsEmpty && identifier.IndexOfAnyExcept(_digits) < 0;
	}

	// VyOS brace format: a "trap-target <address> {" header opens a block that ends at the first later line indented no deeper than the header (a sibling, or the closing brace).
	private static void UpdateTrapTargetContext(string line, int indent, LineState state)
	{
		if (state.TrapTargetIndent >= 0 && indent <= state.TrapTargetIndent)
		{
			state.TrapTargetIndent = -1;
		}

		ReadOnlySpan<char> trimmed = line.AsSpan().Trim();
		if (trimmed.StartsWith("trap-target ", StringComparison.OrdinalIgnoreCase) && trimmed[^1] == '{')
		{
			state.TrapTargetIndent = indent;
		}
	}

	private static void UpdateBlockContext(string line, LineState state)
	{
		state.InKeyChain = line.StartsWith("key chain", StringComparison.OrdinalIgnoreCase);
		state.InFortiSnmpCommunity = line.AsSpan().TrimEnd().Equals("config system snmp community", StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Handles a line that opens (and possibly closes) a private key block; returns <see langword="null"/> when the line does not open one.</summary>
	private static string? TryRedactPrivateKeyStart(string line, LineState state)
	{
		int begin = line.IndexOf("-----BEGIN ", StringComparison.Ordinal);
		if (begin < 0)
		{
			return null;
		}

		int labelEnd = line.IndexOf("-----", begin + 11, StringComparison.Ordinal);
		if (labelEnd < 0 || !line.AsSpan(begin + 11, labelEnd - begin - 11).Contains("PRIVATE KEY", StringComparison.Ordinal))
		{
			return null;
		}

		int bodyStart = labelEnd + 5;
		int end = line.IndexOf("-----END ", bodyStart, StringComparison.Ordinal);
		if (end < 0)
		{
			state.InPrivateKey = true;

			// Key material can follow the BEGIN marker on the same line.
			ReadOnlySpan<char> rest = line.AsSpan(bodyStart);
			return rest.IsWhiteSpace() || rest.Trim().SequenceEqual(MASK)
				? line
				: string.Concat(line.AsSpan(0, bodyStart), MASK);
		}

		// The whole block sits on one line (for example inside a quoted value): mask the body between the markers.
		ReadOnlySpan<char> body = line.AsSpan(bodyStart, end - bodyStart);
		return body.IsWhiteSpace() || body.SequenceEqual(MASK)
			? line
			: string.Concat(line.AsSpan(0, bodyStart), MASK, line.AsSpan(end));
	}

	private static string RedactPrivateKeyBody(string line, LineState state)
	{
		int end = line.IndexOf("-----END ", StringComparison.Ordinal);
		if (end >= 0)
		{
			state.InPrivateKey = false;
			ReadOnlySpan<char> before = line.AsSpan(0, end);
			if (before.IsWhiteSpace() || before.Trim().SequenceEqual(MASK))
			{
				return line;
			}

			return string.Concat(line.AsSpan(0, LeadingWhitespace(line)), MASK, line.AsSpan(end));
		}

		if (IsBlank(line) || line.AsSpan().Trim().SequenceEqual(MASK))
		{
			return line;
		}

		return MaskLine(line, LeadingWhitespace(line));
	}

	private sealed class LineState(IReadOnlyList<StatefulSecretLineRule>? statefulRules, bool builtInStatefulRules)
	{
		/// <summary>Gets whether the stateful rules that the redactor carries itself are applied.</summary>
		public bool BuiltInStatefulRules { get; } = builtInStatefulRules;

		/// <summary>Gets the states of the stateful rules for this call, in the order of the rules: made when the call starts and never shared with another call.</summary>
		public IStatefulSecretLineScan[] Scans { get; } = statefulRules is null ? [] : [.. statefulRules.Select(static rule => rule.Begin())];

		public bool InPrivateKey { get; set; }

		public bool InKeyChain { get; set; }

		public bool InFortiSnmpCommunity { get; set; }

		/// <summary>Gets or sets the indentation of the open VyOS <c>trap-target</c> block header, or <c>-1</c> when none is open.</summary>
		public int TrapTargetIndent { get; set; } = -1;
	}
}
