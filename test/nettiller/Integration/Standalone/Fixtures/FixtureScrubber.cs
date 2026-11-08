// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The pattern rules that take host-specific and secret text out of a recorded session before it is committed as a fixture: the system id, the serial number, the hardware identifier, the MAC address, the host key, the private address of the lab, the last-login line,
/// the value after a secret keyword, a private key or API key printed as a quoted value, the home directory of a user in a path, and the name of the host that was recorded.
/// </summary>
/// <remarks>
/// <para>
/// <b>One rule set, two uses.</b> The recorder applies the rules to what a device sent (<see cref="ScrubReads"/>) and to the results of the live run (<see cref="Scrub"/>), and the scan of the committed fixtures asks the same rules whether anything is left for them to change
/// (<see cref="Findings"/>). A rule keeps the label and replaces the value with <see cref="PLACEHOLDER"/> (the text that the RouterOS captures use for the system id) or, for a secret value, with the mask of the secret masker, so every rule leaves its own output unchanged: scrubbing
/// scrubbed text finds nothing.
/// </para>
/// <para>
/// <b>Chunks.</b> A device sends its text in pieces, and a value can be cut by the end of a piece. <see cref="ScrubReads"/> therefore finds the matches in the text of all read entries joined, and gives a replacement to the entry in which the match starts and removes the matched part from the
/// entries that follow, so a value cut across two pieces is scrubbed all the same and the offsets of the entries stay as they were recorded.
/// </para>
/// </remarks>
internal sealed partial class FixtureScrubber
{
	/// <summary>The text that replaces a system id, a serial number, a hardware identifier, a host key and a last-login time.</summary>
	internal const string PLACEHOLDER = "XXXXXXXXXXX";

	/// <summary>The text that replaces a MAC address.</summary>
	internal const string MAC_PLACEHOLDER = "00:00:00:00:00:00";

	/// <summary>The text that replaces a private IPv4 address of the lab (an address from the ranges of RFC 1918).</summary>
	internal const string ADDRESS_PLACEHOLDER = "192.0.2.1";

	/// <summary>The text that replaces the name of the host that was recorded.</summary>
	internal const string HOST_PLACEHOLDER = "lab-host";

	private const string SECRET_MASK = "********";

	// The mask of the configuration redactor, which a private key block that holds nothing else is left alone for: the scrubbed block is clean for the redactor as well.
	private const string KEY_MASK = "<redacted>";

	private const int REGEX_TIMEOUT_MILLISECONDS = 2000;

	private static readonly Rule[] _fixedRules =
	[
		new("host-key", PrivateKeyBlock(), "-----BEGIN PRIVATE KEY-----" + KEY_MASK + "-----END PRIVATE KEY-----"),
		new("host-key", PublicKeyBlob(), "$1" + PLACEHOLDER),
		new("host-key", BareKeyBlob(), PLACEHOLDER),
		new("host-key", KeyFingerprint(), "$1" + PLACEHOLDER),
		new("host-key", Md5Fingerprint(), "$1" + PLACEHOLDER),
		new("system-id", SystemId(), "$1" + PLACEHOLDER),
		new("serial", SerialNumber(), "$1" + PLACEHOLDER),
		new("hardware-id", HardwareId(), "$1" + PLACEHOLDER),
		new("mac-address", MacAddress(), MAC_PLACEHOLDER),
		new("lab-address", PrivateAddress(), ADDRESS_PLACEHOLDER),
		new("last-login", LastLogin(), "$1 " + PLACEHOLDER),
		new("home-path", HomePath(), "~"),
		new("secret-literal", QuotedPrivateKey(), "$1" + KEY_MASK),
		new("secret-literal", SecretValue(), "$1" + SECRET_MASK),
	];

	private readonly Rule[] _rules;

	/// <summary>Initializes a new instance of the <see cref="FixtureScrubber"/> class.</summary>
	/// <param name="hostNames">The names of the host that was recorded, as the device itself prints them (the host name of a container is a random identifier, so the prompt of the recording carries it); each is replaced by <see cref="HOST_PLACEHOLDER"/>. Names of fewer than three characters are ignored.</param>
	public FixtureScrubber(IEnumerable<string>? hostNames = null)
	{
		IEnumerable<Rule> hostRules = (hostNames ?? [])
			.Where(static name => name.Trim().Length >= 3)
			.Select(static name => new Rule("host-name", new Regex(@"(?:(?<![A-Za-z0-9-])|(?<=\x1B\[[0-9;?]*[A-Za-z]))" + Regex.Escape(name.Trim()) + @"(?![A-Za-z0-9-])", RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(REGEX_TIMEOUT_MILLISECONDS)), HOST_PLACEHOLDER));
		_rules = [.. hostRules, .. _fixedRules];
	}

	/// <summary>Replaces what every rule finds in a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text with the host-specific and secret values replaced; the same text when no rule found anything.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public string Scrub(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		string scrubbed = text;
		foreach (Rule rule in _rules)
		{
			scrubbed = rule.Pattern.Replace(scrubbed, rule.Replacement);
		}

		return scrubbed;
	}

	/// <summary>Names the rules that would change a text.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The names of the rules that find something to replace in the text, once each, in the order of the rules; empty for text that is clean.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<string> Findings(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return [.. _rules.Where(rule => !string.Equals(rule.Pattern.Replace(text, rule.Replacement), text, StringComparison.Ordinal)).Select(static rule => rule.Name).Distinct(StringComparer.Ordinal)];
	}

	/// <summary>Applies the rules to the text that a device sent, with the match of a rule allowed to span several entries.</summary>
	/// <param name="entries">The entries of a recording.</param>
	/// <returns>The entries with the texts of the read entries scrubbed; the offsets, the directions and the other entries are as they were.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="entries"/> is <see langword="null"/>.</exception>
	public IReadOnlyList<TranscriptEntry> ScrubReads(IReadOnlyList<TranscriptEntry> entries)
	{
		ArgumentNullException.ThrowIfNull(entries);

		string?[] texts = [.. entries.Select(static entry => entry.Direction == TranscriptDirection.Read ? entry.Text : null)];
		foreach (Rule rule in _rules)
		{
			texts = Apply(rule, texts);
		}

		return [.. entries.Select((entry, index) => entry.Direction == TranscriptDirection.Read ? entry with { Text = texts[index] } : entry)];
	}

	// Finds the matches of one rule in the joined text of the entries and gives each replacement to the entry in which its match starts.
	private static string?[] Apply(Rule rule, string?[] texts)
	{
		int[] starts = new int[texts.Length];
		StringBuilder joined = new();
		for (int index = 0; index < texts.Length; index++)
		{
			starts[index] = joined.Length;
			_ = joined.Append(texts[index]);
		}

		string all = joined.ToString();
		MatchCollection matches = rule.Pattern.Matches(all);
		if (matches.Count == 0)
		{
			return texts;
		}

		string?[] result = new string?[texts.Length];
		for (int index = 0; index < texts.Length; index++)
		{
			if (texts[index] is null)
			{
				continue;
			}

			int start = starts[index];
			int end = start + texts[index]!.Length;
			int cursor = start;
			StringBuilder text = new();
			foreach (Match match in matches)
			{
				int matchEnd = match.Index + match.Length;
				if (matchEnd <= start)
				{
					continue;
				}

				if (match.Index >= end)
				{
					break;
				}

				if (match.Index > cursor)
				{
					_ = text.Append(all, cursor, match.Index - cursor);
				}

				if (match.Index >= start)
				{
					_ = text.Append(match.Result(rule.Replacement));
				}

				cursor = Math.Min(matchEnd, end);
			}

			if (cursor < end)
			{
				_ = text.Append(all, cursor, end - cursor);
			}

			result[index] = text.Length == 0 ? null : text.ToString();
		}

		return result;
	}

	[GeneratedRegex(@"-----BEGIN [A-Z0-9 ]*PRIVATE KEY-----[\s\S]*?-----END [A-Z0-9 ]*PRIVATE KEY-----", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex PrivateKeyBlock();

	[GeneratedRegex(@"(\b(?:ssh-(?:rsa|dss|ed25519)|ecdsa-sha2-nistp(?:256|384|521))[ \t]+)(?!X{11}(?![A-Za-z0-9+/=]))[A-Za-z0-9+/]{16,}={0,3}", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex PublicKeyBlob();

	[GeneratedRegex(@"(?<![A-Za-z0-9+/])AAAA[A-Za-z0-9+/]{40,}={0,3}", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex BareKeyBlob();

	[GeneratedRegex(@"(\bSHA256:)(?!X{11}(?![A-Za-z0-9+/=]))[A-Za-z0-9+/]{43}={0,1}", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex KeyFingerprint();

	[GeneratedRegex(@"(\bMD5:)(?!X{11}(?![0-9a-f:]))(?:[0-9a-f]{2}:){15}[0-9a-f]{2}(?![0-9a-f:])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex Md5Fingerprint();

	[GeneratedRegex(@"(\bsystem[ _-]id[ \t]*[:=][ \t]*)(?!X{11}(?=\s|\z))\S+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex SystemId();

	[GeneratedRegex(@"(\b(?:serial[ _-]?(?:number|no\.?)?|s/n)[ \t]*[:=](?>[ \t]*))(?!X{11}[ \t]*(?=\r|\n|\z))[^\r\n]*[^\s]", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex SerialNumber();

	[GeneratedRegex(@"(\buuid[ \t]*[:=][ \t]*)(?!X{11}(?=\s|\z))[0-9a-f][0-9a-f-]{7,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex HardwareId();

	[GeneratedRegex(@"(?<![0-9a-f:-])(?:[0-9a-f]{2}[:-]){5}[0-9a-f]{2}(?![0-9a-f:-])", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex MacAddress();

	[GeneratedRegex(@"(?<![\d.])(?:10(?:\.\d{1,3}){3}|172\.(?:1[6-9]|2\d|3[01])(?:\.\d{1,3}){2}|192\.168(?:\.\d{1,3}){2})(?![\d.]*\d)", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex PrivateAddress();

	[GeneratedRegex(@"(?m)^(Last login:)(?! X{11}(?=\r|\n|\z))[^\r\n]*", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex LastLogin();

	[GeneratedRegex(@"/(?:home|Users)/[A-Za-z0-9_][A-Za-z0-9._-]*", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex HomePath();

	[GeneratedRegex(@"(\b(?:password|passwd|passphrase|secret|community|psk|pre-shared-key|encrypted-password|plaintext-password|private-key)\b(?:[ \t]*[:=][ \t]*|[ \t]+)(?>(?:\d{1,2}[ \t]+(?=\S))?))(?!\*{8}(?=\s|\z)|<redacted>)[^\s]+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex SecretValue();

	[GeneratedRegex(@"(\b(?:private key|keys id \S+ key)[ \t]+)'[^'\r\n]*'", RegexOptions.CultureInvariant, REGEX_TIMEOUT_MILLISECONDS)]
	private static partial Regex QuotedPrivateKey();

	private sealed record Rule(string Name, Regex Pattern, string Replacement);
}
