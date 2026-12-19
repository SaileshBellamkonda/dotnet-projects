// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// The secrets of one session, and the scrubber that keeps them out of logs, session text, and exception text.
/// </summary>
/// <remarks>
/// <para>
/// The session holds no secret anywhere else. The login password and the enable secret are given to the set when the session is created, together with the private key and its passphrase, which are scrubbed but never
/// typed. The set receives the values as the connection uses them, so a value decoded from a secret reference is scrubbed exactly like a literal one. A driver hook names the one it wants typed
/// (<see cref="DriverSecret"/>) and the engine reads its text from here to write it, and every text that can reach a log, a transcript, or an exception message goes through
/// <see cref="Scrub"/> first. The set never exposes its values (its <see cref="ToString"/> says nothing), and a secret is written to the device by the one method that reads it.
/// </para>
/// <para>
/// <b>The scrubber is token aware.</b> A secret of at least <see cref="ANYWHERE_LENGTH"/> characters is masked wherever it occurs: a long secret inside another word is still the secret.
/// A shorter secret is masked only when it stands alone, which means that the characters next to it, if its own edge character is a letter, digit or underscore, are not letters, digits
/// or underscores: a three-character password must not turn every word that contains it into a mask, and it must not survive when it is printed on its own. A secret shorter than
/// <see cref="MINIMUM_LENGTH"/> characters is not masked at all, because a mask would mangle ordinary text and a one-character secret protects nothing. Overlapping and adjacent
/// occurrences are masked as one run, and the mask has a fixed length, so the text does not tell how long the secret is. The text may span lines, and a secret that holds a line break is
/// found as it is and with each line end: a line feed, a carriage return, both, and the line separator of the session, each with and without the line breaks that end the secret.
/// </para>
/// <para>
/// The lengths and the mask above are those of the session, <see cref="SecretProfile.Session"/>. Another <see cref="SecretProfile"/> sets its own, and can add rules for text that leaves the session.
/// </para>
/// </remarks>
internal sealed class SecretSet
{
	/// <summary>The length from which a secret is masked wherever it occurs.</summary>
	internal const int ANYWHERE_LENGTH = 8;

	/// <summary>The length below which a secret is not masked at all.</summary>
	internal const int MINIMUM_LENGTH = 3;

	/// <summary>The text that replaces a secret.</summary>
	internal const string MASK = "********";

	/// <summary>The length from which a line of a secret, or the secret unwrapped, is masked under <see cref="SecretProfile.ExtraRules"/>: shorter text would match unrelated text.</summary>
	internal const int LINE_LENGTH = 8;

	private const string PEM_ARMOR = "-----";

	private readonly string? _password;

	private readonly string? _enableSecret;

	private readonly string[] _tokens;

	// The unwrapped form of each secret of several lines, matched with the line breaks of the text left out; only the extra rules of a profile make them.
	private readonly string[] _unwrapped;

	private readonly SecretProfile _profile;

	/// <summary>Initializes a new instance of the <see cref="SecretSet"/> class.</summary>
	/// <param name="password">The login password, or <see langword="null"/> when there is none.</param>
	/// <param name="enableSecret">The enable secret, or <see langword="null"/> when there is none.</param>
	/// <param name="others">More values that must never reach a log (the private key and its passphrase); they are scrubbed but cannot be typed.</param>
	/// <param name="newLine">The line separator of the text of the session, or <see langword="null"/> for text that keeps the line ends it came with.</param>
	/// <param name="profile">How the secrets are found and masked, or <see langword="null"/> for <see cref="SecretProfile.Session"/>.</param>
	internal SecretSet(string? password, string? enableSecret, IEnumerable<string?>? others = null, string? newLine = null, SecretProfile? profile = null)
	{
		_profile = profile ?? SecretProfile.Session;
		_password = string.IsNullOrEmpty(password) ? null : password;
		_enableSecret = string.IsNullOrEmpty(enableSecret) ? null : enableSecret;

		HashSet<string> tokens = new(StringComparer.Ordinal);
		HashSet<string> unwrapped = new(StringComparer.Ordinal);
		// TextToType types the enable secret without its trailing white space, so the device can echo that form.
		foreach (string? value in (string?[])[_password, _enableSecret, _enableSecret?.TrimEnd(), .. others ?? []])
		{
			if (string.IsNullOrEmpty(value))
			{
				continue;
			}

			Register(tokens, value, newLine);
			if (_profile.ExtraRules)
			{
				RegisterExtraForms(tokens, unwrapped, value);
			}
		}

		_tokens = [.. tokens.OrderByDescending(static token => token.Length).ThenBy(static token => token, StringComparer.Ordinal)];
		_unwrapped = [.. unwrapped.OrderByDescending(static form => form.Length).ThenBy(static form => form, StringComparer.Ordinal)];
	}

	/// <summary>Gets whether the set masks nothing.</summary>
	/// <value><see langword="true"/> when no registered secret is long enough to be masked.</value>
	internal bool IsEmpty => _tokens.Length == 0 && _unwrapped.Length == 0;

	/// <summary>Gets the text that replaces a secret under the profile of the set.</summary>
	/// <value>The mask.</value>
	internal string MaskText => _profile.Mask;

	/// <summary>Gets the length of the longest secret the set masks.</summary>
	/// <value>
	/// The length in characters; zero when <see cref="IsEmpty"/>. A text is scrubbed whole only if it is cut no closer than this to the start of a secret. It does not count an unwrapped form, which only the extra rules of a
	/// profile make; the set of a session has none.
	/// </value>
	internal int LongestLength => _tokens.Length == 0 ? 0 : _tokens[0].Length;

	/// <summary>Determines whether the session has a secret of a kind.</summary>
	/// <param name="secret">The kind.</param>
	/// <returns><see langword="true"/> when a non-empty secret of that kind was configured.</returns>
	internal bool Has(DriverSecret secret) => Lookup(secret) is not null;

	/// <summary>Gets the text to type for a secret.</summary>
	/// <param name="secret">The kind.</param>
	/// <param name="enterSequence">The Enter sequence of the platform.</param>
	/// <returns>The password followed by the Enter sequence as it was configured (trailing white space is part of a password), or the enable secret without trailing white space followed by the Enter sequence.</returns>
	/// <exception cref="DeviceAuthenticationException">No secret of that kind was configured; an empty answer to a password prompt can lock an account, so nothing is typed. The message names the kind only.</exception>
	/// <remarks>Only the engine's write path calls this method.</remarks>
	internal string TextToType(DriverSecret secret, string enterSequence)
	{
		ArgumentNullException.ThrowIfNull(enterSequence);

		string value = Lookup(secret)
			?? throw new DeviceAuthenticationException(
				secret == DriverSecret.PrivilegedModeSecret
					? "The device asked for the enable secret, but none is configured for this session, so nothing was typed."
					: "The device asked for the login password, but none is configured for this session, so nothing was typed.");
		return (secret == DriverSecret.PrivilegedModeSecret ? value.TrimEnd() : value) + enterSequence;
	}

	/// <summary>Replaces every occurrence of a registered secret with <see cref="MaskText"/>.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns>The scrubbed text; the same instance when nothing was masked; <see cref="string.Empty"/> for <see langword="null"/>.</returns>
	internal string Scrub(string? text)
	{
		if (string.IsNullOrEmpty(text))
		{
			return string.Empty;
		}

		if (IsEmpty)
		{
			return text;
		}

		List<(int Start, int End)> spans = MergedSpans(text);
		return spans.Count == 0 ? text : Mask(text, text.Length, spans);
	}

	/// <summary>Determines whether a text holds a secret that <see cref="Scrub"/> would mask.</summary>
	/// <param name="text">The text, or <see langword="null"/>.</param>
	/// <returns><see langword="true"/> when at least one occurrence is found under the token rule of the class; <see langword="false"/> for <see langword="null"/>, empty text and a set that masks nothing.</returns>
	internal bool Contains(string? text) => !string.IsNullOrEmpty(text) && !IsEmpty && MergedSpans(text).Count > 0;

	/// <summary>Scrubs the part of a text that is settled and holds back the end that later text could still turn into a secret.</summary>
	/// <param name="text">The end held back from the previous piece followed by the new piece.</param>
	/// <param name="held">
	/// When this method returns, the end of <paramref name="text"/>, unmasked, that is not released yet: it starts at the earliest position from which the rest of the text is the beginning of a secret, a complete
	/// secret included, or at the start of an occurrence to be masked that spans that position, together with those that overlap it. It is <see cref="string.Empty"/> when everything is released.
	/// </param>
	/// <returns>The text in front of <paramref name="held"/>, with every secret masked.</returns>
	/// <remarks>
	/// The start of <paramref name="text"/> counts as a word boundary, so a short secret there can be masked although the text released before ends in a word character. Occurrences that only touch and fall on the two
	/// sides of the start of the held end each get their own mask.
	/// </remarks>
	internal string ScrubHoldingTail(string text, out string held)
	{
		ArgumentNullException.ThrowIfNull(text);

		List<(int Start, int End)> spans = MergedSpans(text);
		int cut = PendingStart(text);
		int before;
		do
		{
			before = cut;
			foreach ((int start, int end) in spans)
			{
				// An occurrence is released whole or not at all. One that only touches the held end does not span it, or back-to-back repeats would be held without bound.
				if (start < cut && cut < end)
				{
					cut = start;
				}
			}

			cut = BeforeShortSecrets(text, cut, spans);
		}
		while (cut < before);

		held = text[cut..];
		return spans.Count == 0 ? text[..cut] : Mask(text, cut, spans);
	}

	/// <summary>Finds the earliest position from which the rest of a text is the beginning of a secret, a complete secret included.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The position, or the length of <paramref name="text"/> when no end of it can be the beginning of a secret.</returns>
	private int PendingStart(string text)
	{
		int earliest = text.Length;
		foreach (string token in _tokens)
		{
			// An end that is longer than the secret cannot be its beginning, and a position from the earliest one found on cannot improve it.
			for (int start = Math.Max(0, text.Length - token.Length); start < earliest; start++)
			{
				// The same word boundary as for a complete occurrence: a short secret does not begin inside a word.
				// Under the extra rules the character in front can still turn out to be part of a secret and be masked, so it decides nothing here.
				if (token.AsSpan().StartsWith(text.AsSpan(start), StringComparison.Ordinal)
					&& (_profile.ExtraRules || token.Length >= _profile.AnywhereLength || start == 0 || !IsWordCharacter(token[0]) || !IsWordCharacter(text[start - 1])))
				{
					earliest = start;
				}
			}
		}

		return PendingUnwrappedStart(text, earliest);
	}

	// The earliest position from which the rest of the text, line breaks left out, is the beginning of an unwrapped form, or earliest when none begins before it.
	private int PendingUnwrappedStart(string text, int earliest)
	{
		if (_unwrapped.Length == 0)
		{
			return earliest;
		}

		(string flat, int[] origin) = Flatten(text);
		foreach (string form in _unwrapped)
		{
			for (int start = Math.Max(0, flat.Length - form.Length); start < flat.Length && origin[start] < earliest; start++)
			{
				if (form.AsSpan().StartsWith(flat.AsSpan(start), StringComparison.Ordinal))
				{
					earliest = origin[start];
				}
			}
		}

		return earliest;
	}

	// Under the extra rules a mask beside a short secret is a token boundary, so a short secret that reaches into the held end, or touches it, is held with it: what follows it may yet be masked.
	private int BeforeShortSecrets(string text, int cut, List<(int Start, int End)> spans)
	{
		if (!_profile.ExtraRules || cut == text.Length)
		{
			return cut;
		}

		foreach (string token in _tokens)
		{
			if (token.Length >= _profile.AnywhereLength)
			{
				continue;
			}

			for (int start = Math.Max(0, cut - token.Length); start < cut && start + token.Length <= text.Length; start++)
			{
				int end = start + token.Length;
				if (text.AsSpan(start, token.Length).SequenceEqual(token) && !spans.Exists(span => span.Start <= start && span.End >= end))
				{
					return start;
				}
			}
		}

		return cut;
	}

	private static (string Flat, int[] Origin) Flatten(string text)
	{
		StringBuilder flat = new(text.Length);
		int[] origin = new int[text.Length];
		for (int index = 0; index < text.Length; index++)
		{
			if (text[index] is not ('\r' or '\n'))
			{
				origin[flat.Length] = index;
				_ = flat.Append(text[index]);
			}
		}

		return (flat.ToString(), origin);
	}

	/// <summary>Finds every occurrence of every secret and merges the occurrences that overlap.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The spans to mask, in order; they do not overlap, but one can start where the one before ends.</returns>
	private List<(int Start, int End)> MergedSpans(string text)
	{
		List<(int Start, int End)> spans = [];
		if (_profile.ExtraRules)
		{
			CollectWithExtraRules(text, spans);
		}
		else
		{
			foreach (string token in _tokens)
			{
				CollectSpans(text, token, spans, masked: null);
			}
		}

		if (spans.Count == 0)
		{
			return spans;
		}

		spans.Sort(static (left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : right.End.CompareTo(left.End));

		List<(int Start, int End)> merged = [];
		int index = 0;
		while (index < spans.Count)
		{
			(int start, int end) = spans[index];
			index++;
			while (index < spans.Count && spans[index].Start < end)
			{
				end = Math.Max(end, spans[index].End);
				index++;
			}

			merged.Add((start, end));
		}

		return merged;
	}

	// A short secret beside a mask is a token, and masking it can turn its neighbour into one, so the short ones are looked for until no further character is masked.
	private void CollectWithExtraRules(string text, List<(int Start, int End)> spans)
	{
		CollectUnwrappedSpans(text, spans);
		foreach (string token in _tokens)
		{
			if (token.Length >= _profile.AnywhereLength)
			{
				CollectSpans(text, token, spans, masked: null);
			}
		}

		bool[] masked = new bool[text.Length];
		bool grew;
		do
		{
			foreach (string token in _tokens)
			{
				if (token.Length < _profile.AnywhereLength)
				{
					CollectSpans(text, token, spans, masked);
				}
			}

			grew = false;
			foreach ((int start, int end) in spans)
			{
				for (int index = start; index < end; index++)
				{
					grew |= !masked[index];
					masked[index] = true;
				}
			}
		}
		while (grew);
	}

	// Each run of the text that holds an unwrapped form once its line breaks are left out, the line breaks inside it included.
	private void CollectUnwrappedSpans(string text, List<(int Start, int End)> spans)
	{
		if (_unwrapped.Length == 0)
		{
			return;
		}

		(string flat, int[] origin) = Flatten(text);
		foreach (string form in _unwrapped)
		{
			for (int found = flat.IndexOf(form, StringComparison.Ordinal); found >= 0; found = flat.IndexOf(form, found + 1, StringComparison.Ordinal))
			{
				spans.Add((origin[found], origin[found + form.Length - 1] + 1));
			}
		}
	}

	/// <summary>Replaces each span that lies inside the first <paramref name="length"/> characters with the mask; spans that touch share one.</summary>
	/// <param name="text">The text.</param>
	/// <param name="length">How many characters of the text are released; no span in <paramref name="spans"/> crosses this position.</param>
	/// <param name="spans">The merged spans of <paramref name="text"/>.</param>
	/// <returns>The masked text, <paramref name="length"/> characters long before masking.</returns>
	private string Mask(string text, int length, List<(int Start, int End)> spans)
	{
		StringBuilder builder = new(length);
		int position = 0;
		foreach ((int start, int end) in spans)
		{
			if (start >= length)
			{
				break;
			}

			if (position == 0 || start > position)
			{
				_ = builder.Append(text, position, start - position).Append(_profile.Mask);
			}

			position = end;
		}

		return builder.Append(text, position, length - position).ToString();
	}

	/// <inheritdoc/>
	public override string ToString() => "SecretSet { redacted }";

	private void Register(HashSet<string> tokens, string value, string? newLine)
	{
		Add(tokens, value);
		if (value.AsSpan().IndexOfAny('\r', '\n') < 0)
		{
			return;
		}

		// The text that is read has the line ends of the device or the separator of the session, not those of the configured value.
		string lines = value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
		// A device can print a value without the line break that closes it, between the quotes of a configuration line for example.
		string open = lines.TrimEnd('\n');
		foreach (string lineEnd in (ReadOnlySpan<string>)["\n", "\r\n", "\r", newLine ?? "\n"])
		{
			Add(tokens, lines.Replace("\n", lineEnd, StringComparison.Ordinal));
			Add(tokens, open.Replace("\n", lineEnd, StringComparison.Ordinal));
		}
	}

	// The forms of SecretProfile.ExtraRules: the lines of a secret of several lines, the secret with its line breaks written as the two characters backslash and n (as a JSON or log encoding writes them), and unwrapped,
	// with and without the BEGIN and END lines of a PEM key.
	private void RegisterExtraForms(HashSet<string> tokens, HashSet<string> unwrapped, string value)
	{
		if (value.AsSpan().IndexOfAny('\r', '\n') < 0)
		{
			return;
		}

		string[] lines = value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
		foreach (string line in lines)
		{
			if (line.Length >= LINE_LENGTH)
			{
				_ = tokens.Add(line);
			}
		}

		Add(tokens, value.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal));
		Add(tokens, value.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace("\n", "\\n", StringComparison.Ordinal));

		foreach (string form in (string[])[string.Concat(lines), string.Concat(lines.Where(static line => !line.StartsWith(PEM_ARMOR, StringComparison.Ordinal)))])
		{
			if (form.Length >= LINE_LENGTH)
			{
				_ = unwrapped.Add(form);
			}
		}
	}

	private void Add(HashSet<string> tokens, string token)
	{
		if (token.Length >= _profile.MinimumLength)
		{
			_ = tokens.Add(token);
		}
	}

	private static bool IsWordCharacter(char character) => char.IsLetterOrDigit(character) || character == '_';

	// The occurrences of one secret; a short one counts only where it is bounded, and a character that is masked already bounds it.
	private void CollectSpans(string text, string token, List<(int Start, int End)> spans, bool[]? masked)
	{
		bool anywhere = token.Length >= _profile.AnywhereLength;
		bool boundedAtStart = _profile.ExtraRules || IsWordCharacter(token[0]);
		bool boundedAtEnd = _profile.ExtraRules || IsWordCharacter(token[^1]);

		int from = 0;
		while (from <= text.Length - token.Length)
		{
			int found = text.IndexOf(token, from, StringComparison.Ordinal);
			if (found < 0)
			{
				return;
			}

			int end = found + token.Length;
			bool startsAtBoundary = !boundedAtStart || found == 0 || !IsWordCharacter(text[found - 1]) || masked?[found - 1] == true;
			bool endsAtBoundary = !boundedAtEnd || end == text.Length || !IsWordCharacter(text[end]) || masked?[end] == true;
			if (anywhere || (startsAtBoundary && endsAtBoundary))
			{
				spans.Add((found, end));
			}

			from = found + 1;
		}
	}

	private string? Lookup(DriverSecret secret) => secret switch
	{
		DriverSecret.Password => _password,
		DriverSecret.PrivilegedModeSecret => _enableSecret,
		_ => null,
	};
}
