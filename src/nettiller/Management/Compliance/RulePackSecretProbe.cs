// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Tests whether a literal of a rule names a value that redaction masks. The engine only sees redacted text, so such a literal could never be found, and an absent
/// rule with it would pass on every device.
/// </summary>
/// <remarks>
/// <para>
/// The literal is written into a small configuration and redacted as an archived one is. It is written alone and below the literal lines of the sections around it,
/// because some values are masked only inside their block, and also as a brace format writes it.
/// </para>
/// <para>
/// This refuses a rule early and says why. It is not what keeps such a rule from passing: at evaluation a mask where a literal asks for text is undecided.
/// </para>
/// </remarks>
internal static class RulePackSecretProbe
{
	private const string ANY = "<any>";

	// What <any> may stand for. Both are tried, because some places take a number only, and redaction reads a word there as a value. The number is too long to be
	// read as the way a value is stored.
	private static readonly string[] _anyWords = ["word", "1000"];

	// The words with which a device says how a value is stored. A literal that ends in one is the start of a line, and the value follows it.
	private static readonly FrozenSet<string> _storageWords = FrozenSet.Create(
		StringComparer.OrdinalIgnoreCase,
		"8a", "ascii", "ascii-text", "cipher", "clear", "enc", "encrypted", "hash", "hex", "hexadecimal", "irreversible-cipher", "md5", "pbkdf2", "plain", "plain-text", "plaintext", "scrypt",
		"sha256", "sha512", "simple");

	/// <summary>Tests one literal.</summary>
	/// <param name="literal">The literal.</param>
	/// <param name="parents">The literal lines of the sections around it, outermost first.</param>
	/// <param name="opensSection">Whether the literal is the parent line of a section.</param>
	/// <param name="patterns">The secret line patterns of one platform, applied with the built-in rules.</param>
	/// <returns><see langword="true"/> when redaction changes the literal in one of the places it can stand, whatever <c>&lt;any&gt;</c> stands for.</returns>
	/// <exception cref="ArgumentException">A pattern is not a valid regular expression.</exception>
	internal static bool IsMasked(string literal, IReadOnlyList<string> parents, bool opensSection, IReadOnlyList<string> patterns) =>
		_anyWords.All(word => IsMasked(literal, word, parents, opensSection, patterns));

	private static bool IsMasked(string literal, string word, IReadOnlyList<string> parents, bool opensSection, IReadOnlyList<string> patterns)
	{
		string line = Written(literal, word);
		if (EndsInStorageWord(line))
		{
			line = $"{line} {ConfigRedactor.MASK}";
		}

		// Some rules mask to the end of a line, the brace or semicolon included. After a mask there is no value left to find, and the added character would be taken for one.
		bool endsHidden = line.EndsWith(ConfigRedactor.MASK, StringComparison.Ordinal);
		if (Changes([], line, patterns) || (opensSection && !endsHidden && Changes([], line + " {", patterns)))
		{
			return true;
		}

		if (parents.Count == 0)
		{
			return false;
		}

		string[] plain = [.. parents.Select(parent => Written(parent, word))];
		string[] braced = [.. plain.Select(static parent => parent.EndsWith('{') ? parent : parent + " {")];
		return Changes(plain, line, patterns) || Changes(braced, line, patterns) || (!endsHidden && Changes(braced, line + ";", patterns));
	}

	private static string Written(string literal, string word) => literal.Replace(ANY, word, StringComparison.Ordinal);

	private static bool EndsInStorageWord(string line)
	{
		string[] words = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		if (words.Length < 2)
		{
			return false;
		}

		string last = words[^1];
		return _storageWords.Contains(last) || (last.Length <= 2 && last.All(char.IsAsciiDigit));
	}

	// Each parent is indented one step more than the one around it, as a device prints a block. Only the last line is judged: a parent is tested on its own.
	private static bool Changes(string[] parents, string line, IReadOnlyList<string> patterns)
	{
		string last = new string(' ', parents.Length * 2) + line;
		string text = string.Join('\n', [.. parents.Select(static (parent, depth) => new string(' ', depth * 2) + parent), last]);
		string redacted = ConfigRedactor.Redact(text, patterns);
		return !string.Equals(redacted[(redacted.LastIndexOf('\n') + 1)..], last, StringComparison.Ordinal);
	}
}
