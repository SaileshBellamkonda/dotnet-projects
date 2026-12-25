// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

namespace GoldBull.NetTiller.Core.Configuration;

public static partial class ConfigRedactor
{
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
					// Two quotes count here: the line is over-long and nothing else scans it, so a rule that hits it at all has it masked.
					if (IsReplaceable(capture))
					{
						return true;
					}
				}
			}
		}

		return false;
	}

	private static bool IsReplaceable(Capture capture) => capture.Length != 0 && !capture.ValueSpan.SequenceEqual(MASK) && !IsDeviceMask(capture.ValueSpan);

	// An empty quoted value holds nothing: VyOS prints plaintext-password "" once it has hashed a password, which a reader has to tell from a password in clear.
	private static bool IsMaskable(Capture capture) => IsReplaceable(capture) && capture.ValueSpan is not ("\"\"" or "''");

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

	// A block is open from its header to the first later line that is indented no deeper than the header (a sibling, the closing brace, or "end").
	private static void UpdateOpenBlocks(string line, int indent, LineState state)
	{
		ReadOnlySpan<char> trimmed = line.AsSpan().Trim();
		state.TrapTargetIndent = OpenBlock(state.TrapTargetIndent, indent, trimmed.StartsWith("trap-target ", StringComparison.OrdinalIgnoreCase) && trimmed[^1] == '{');
		state.FortiSnmpIndent = OpenBlock(state.FortiSnmpIndent, indent, trimmed.Equals("config system snmp community", StringComparison.OrdinalIgnoreCase));
		state.HsrpIndent = OpenBlock(state.HsrpIndent, indent, trimmed.Length > 5 && trimmed.StartsWith("hsrp ", StringComparison.OrdinalIgnoreCase) && char.IsAsciiDigit(trimmed[5]));
		state.SnmpBlockIndent = OpenBlock(state.SnmpBlockIndent, indent, IsSnmpBlockHeader(trimmed));
	}

	// The indentation of the header of the block that is open after a line, or -1.
	private static int OpenBlock(int open, int indent, bool isHeader) => isHeader ? indent : indent > open ? open : -1;

	// Junos puts "inactive:" or "protect:" in front of a block that is switched off or locked.
	private static bool IsSnmpBlockHeader(ReadOnlySpan<char> trimmed) =>
		trimmed.Equals("snmp {", StringComparison.OrdinalIgnoreCase)
		|| trimmed.Equals("inactive: snmp {", StringComparison.OrdinalIgnoreCase)
		|| trimmed.Equals("protect: snmp {", StringComparison.OrdinalIgnoreCase);
}
