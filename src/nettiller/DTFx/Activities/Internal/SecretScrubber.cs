// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities.Internal;

/// <summary>
/// Removes the worker's configured secret values from text before it is returned in a result or a failure.
/// </summary>
/// <remarks>
/// <para>
/// A secret of at least <see cref="MIN_SECRET_LENGTH"/> characters is replaced wherever it occurs, even inside a longer word. A shorter secret (one to three characters) is replaced in exact-match mode only: an
/// occurrence is a token, and is replaced, when the character before it and the character after it, if there is one, is not a letter, a digit or an underscore; so a short password that is echoed on its own
/// (<c>password is ab.</c>) is masked, and the same characters inside a longer word (<c>table</c>) are left alone. A short secret that is part of a longer secret is masked with it, because the longer secrets are replaced first.
/// A multi-line secret (such as a PEM private key) is scrubbed as a whole and line by line (lines of at least <see cref="MIN_SECRET_LINE_LENGTH"/> characters), in its form with <c>\n</c> instead of the line breaks (the two
/// characters backslash and n, as a JSON or log encoding writes them), and in its unwrapped form: the text of the key with every line break removed (the lines of its body alone for a PEM key, without the BEGIN and END lines, and with them).
/// The unwrapped form is found whatever the line width the text is wrapped at, so a key that was re-wrapped at another width is masked as one run, and the mask replaces the line breaks inside the run.
/// Only the secrets that the options of the credential domain hold (<see cref="NetTillerOptions"/>) and the secrets that the <see cref="ISecretsContributor"/> instances of the domain supply (the SSH protocol supplies those of its jump host)
/// are known. Two kinds are not: credentials that a credential provider supplies per device, and the content of a key file that an option only names by a path (<see cref="NetTillerOptions.PrivateKeyPath"/>, or the like in the options of a protocol).
/// The Core library scrubs the secrets it uses from its own messages; this scrubber is the second line, so a secret of those two kinds is protected by the
/// first line only, and a worker that must not rely on that supplies such secrets as option values.
/// </para>
/// </remarks>
internal sealed class SecretScrubber
{
	internal const int MIN_SECRET_LENGTH = 4;
	internal const int MIN_SECRET_LINE_LENGTH = 8;
	internal const string REPLACEMENT = "***";

	private const string PEM_ARMOR = "-----";

	// Secrets replaced wherever they occur, longest first.
	private readonly string[] _secrets;

	// Secrets of one to three characters, replaced only as a whole token, longest first.
	private readonly string[] _exactSecrets;

	// The unwrapped form of each multi-line secret, matched with the line breaks of the text left out, longest first.
	private readonly string[] _unwrappedSecrets;

	/// <summary>
	/// Initializes a new instance of the <see cref="SecretScrubber"/> class.
	/// </summary>
	/// <param name="secrets">The secret values to remove. <see langword="null"/> and empty values are ignored; a value shorter than <see cref="MIN_SECRET_LENGTH"/> characters is replaced as a whole token only.</param>
	public SecretScrubber(IEnumerable<string?> secrets)
	{
		ArgumentNullException.ThrowIfNull(secrets);

		HashSet<string> distinct = new(StringComparer.Ordinal);
		HashSet<string> exact = new(StringComparer.Ordinal);
		HashSet<string> unwrapped = new(StringComparer.Ordinal);
		foreach (string? secret in secrets)
		{
			if (string.IsNullOrEmpty(secret))
			{
				continue;
			}

			AddSecret(secret, distinct, exact);

			if (secret.Contains('\n', StringComparison.Ordinal) || secret.Contains('\r', StringComparison.Ordinal))
			{
				string[] lines = secret.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
				foreach (string line in lines)
				{
					if (line.Length >= MIN_SECRET_LINE_LENGTH)
					{
						distinct.Add(line);
					}
				}

				// The form a JSON or log encoding writes: the line breaks as the two characters backslash and n.
				AddSecret(secret.Replace("\r", "\\r", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal), distinct, exact);
				AddSecret(secret.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Replace("\n", "\\n", StringComparison.Ordinal), distinct, exact);

				AddUnwrapped(string.Concat(lines), unwrapped);
				AddUnwrapped(string.Concat(lines.Where(static l => !l.StartsWith(PEM_ARMOR, StringComparison.Ordinal))), unwrapped);
			}
		}

		// Longest first so a secret that contains another is removed as a whole.
		_secrets = [.. distinct.OrderByDescending(static s => s.Length).ThenBy(static s => s, StringComparer.Ordinal)];
		_exactSecrets = [.. exact.OrderByDescending(static s => s.Length).ThenBy(static s => s, StringComparer.Ordinal)];
		_unwrappedSecrets = [.. unwrapped.OrderByDescending(static s => s.Length).ThenBy(static s => s, StringComparer.Ordinal)];
	}

	/// <summary>
	/// Creates a scrubber for every secret held by a set of Core options.
	/// </summary>
	/// <param name="options">The Core options.</param>
	/// <returns>A scrubber that removes the password, enable secret, private key, and key passphrase.</returns>
	public static SecretScrubber FromOptions(NetTillerOptions options) => FromCredentialDomain(options, contributors: null);

	/// <summary>
	/// Creates a scrubber for every secret that the options of a credential domain hold, and for every secret that the secrets contributors of the domain supply, such as those of the jump host the SSH transport connects through.
	/// </summary>
	/// <param name="options">The Core options of the domain.</param>
	/// <param name="contributors">The secrets contributors of the same domain, or <see langword="null"/> when the domain has none. Each one is asked once, by this call, and the answer is not kept up to date.</param>
	/// <param name="configHashKey">The base64 text of the key of the keyed hash that the worker holds (<see cref="NetTillerActivityOptions.ConfigHashKey"/>), or <see langword="null"/> for none.</param>
	/// <returns>
	/// A scrubber that removes the password, enable secret, private key and key passphrase of the device, and every secret that a contributor supplies (for SSH, the password, private key and key passphrase of the jump host).
	/// </returns>
	/// <remarks>
	/// The secrets of a protocol are credentials of the domain like any other: an error of the SSH transport that names the hop can carry the text the hop printed, and the activity layer is the last place that can
	/// keep it out of a workflow history. The values are taken whole and as they are, so a multi-line private key is scrubbed as a whole and line by line by the constructor. What the scrubber cannot know is listed in the
	/// remarks of the type: credentials that a credential provider supplies per device, and the content of a key file that is only named by a path.
	/// </remarks>
	public static SecretScrubber FromCredentialDomain(NetTillerOptions options, IEnumerable<ISecretsContributor>? contributors, string? configHashKey = null)
	{
		ArgumentNullException.ThrowIfNull(options);

		// The key of the keyed hash is a secret of the worker like the credentials: a configuration or a message that prints it is scrubbed.
		List<string?> secrets = [options.Password, options.PrivilegedModeSecret, options.PrivateKey, options.PrivateKeyPassphrase, configHashKey];
		if (contributors is not null)
		{
			foreach (ISecretsContributor contributor in contributors)
			{
				secrets.AddRange(contributor.GetSecrets());
			}
		}

		return new(secrets);
	}

	/// <summary>
	/// Gets whether the scrubber holds any secret.
	/// </summary>
	/// <value><see langword="true"/> when there is nothing to scrub.</value>
	public bool IsEmpty => _secrets.Length == 0 && _exactSecrets.Length == 0 && _unwrappedSecrets.Length == 0;

	/// <summary>
	/// Removes every configured secret from <paramref name="text"/>.
	/// </summary>
	/// <param name="text">The text to scrub, or <see langword="null"/>.</param>
	/// <returns><paramref name="text"/> with every secret replaced by <see cref="REPLACEMENT"/>; <see langword="null"/> when <paramref name="text"/> is <see langword="null"/>.</returns>
	[return: NotNullIfNotNull(nameof(text))]
	public string? Scrub(string? text)
	{
		if (string.IsNullOrEmpty(text) || IsEmpty)
		{
			return text;
		}

		string result = ReplaceUnwrapped(text);
		foreach (string secret in _secrets)
		{
			result = result.Replace(secret, REPLACEMENT, StringComparison.Ordinal);
		}

		foreach (string secret in _exactSecrets)
		{
			result = ReplaceTokens(result, secret);
		}

		return result;
	}

	private static void AddSecret(string secret, HashSet<string> distinct, HashSet<string> exact)
	{
		if (secret.Length >= MIN_SECRET_LENGTH)
		{
			distinct.Add(secret);
		}
		else
		{
			exact.Add(secret);
		}
	}

	// A key that is wrapped at a line width shorter than eight characters is not worth matching with the line breaks left out: it would match unrelated text.
	private static void AddUnwrapped(string unwrapped, HashSet<string> secrets)
	{
		if (unwrapped.Length >= MIN_SECRET_LINE_LENGTH)
		{
			secrets.Add(unwrapped);
		}
	}

	private static bool IsWordCharacter(char c) => char.IsLetterOrDigit(c) || c == '_';

	// Replaces each occurrence of the secret that is a token: not preceded and not followed by a letter, a digit or an underscore.
	private static string ReplaceTokens(string text, string secret)
	{
		int index = text.IndexOf(secret, StringComparison.Ordinal);
		if (index < 0)
		{
			return text;
		}

		StringBuilder builder = new(text.Length);
		int copied = 0;
		while (index >= 0)
		{
			int end = index + secret.Length;
			bool startsToken = index == 0 || !IsWordCharacter(text[index - 1]);
			bool endsToken = end == text.Length || !IsWordCharacter(text[end]);
			if (startsToken && endsToken)
			{
				builder.Append(text, copied, index - copied).Append(REPLACEMENT);
				copied = end;
				index = text.IndexOf(secret, end, StringComparison.Ordinal);
			}
			else
			{
				index = text.IndexOf(secret, index + 1, StringComparison.Ordinal);
			}
		}

		return builder.Append(text, copied, text.Length - copied).ToString();
	}

	// Replaces each run of the text that holds an unwrapped secret once its line breaks are left out; the run, line breaks included, becomes one replacement.
	private string ReplaceUnwrapped(string text)
	{
		if (_unwrappedSecrets.Length == 0)
		{
			return text;
		}

		StringBuilder flat = new(text.Length);
		int[] origin = new int[text.Length];
		for (int i = 0; i < text.Length; i++)
		{
			if (text[i] is not ('\r' or '\n'))
			{
				origin[flat.Length] = i;
				flat.Append(text[i]);
			}
		}

		string flattened = flat.ToString();
		bool[] covered = new bool[text.Length];
		bool any = false;
		foreach (string secret in _unwrappedSecrets)
		{
			int index = flattened.IndexOf(secret, StringComparison.Ordinal);
			while (index >= 0)
			{
				int start = origin[index];
				int last = origin[index + secret.Length - 1];
				if (covered.AsSpan(start, last - start + 1).Contains(true))
				{
					index = flattened.IndexOf(secret, index + 1, StringComparison.Ordinal);
					continue;
				}

				covered.AsSpan(start, last - start + 1).Fill(true);
				any = true;
				index = flattened.IndexOf(secret, index + secret.Length, StringComparison.Ordinal);
			}
		}

		if (!any)
		{
			return text;
		}

		StringBuilder result = new(text.Length);
		for (int i = 0; i < text.Length; i++)
		{
			if (!covered[i])
			{
				result.Append(text[i]);
			}
			else if (i == 0 || !covered[i - 1])
			{
				result.Append(REPLACEMENT);
			}
		}

		return result.ToString();
	}
}
