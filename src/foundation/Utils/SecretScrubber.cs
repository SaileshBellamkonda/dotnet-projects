// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace GoldBull.Utils;

/// <summary>Takes known secrets out of a text that a program or a service wrote.</summary>
/// <remarks>
/// <para>
/// A secret is looked for as given, trimmed, with LF and with CRLF line ends, and line by line when a line is long enough. Each of these is also
/// looked for as a JSON text writes it. Any other transformation, such as Base64, is not found.
/// </para>
/// </remarks>
public sealed class SecretScrubber
{
	private const string REDACTED = "[redacted]";

	private readonly string[] _forms;

	/// <summary>Initializes a new instance of the <see cref="SecretScrubber"/> class.</summary>
	/// <param name="secrets">The secret values; blank ones are ignored.</param>
	/// <param name="minLineLength">The length from which a single line of a secret counts, since shorter ones are ordinary words.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="secrets"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when <paramref name="minLineLength"/> is zero or negative.</exception>
	/// <exception cref="ArgumentException">Thrown when a secret is not valid UTF-16.</exception>
	public SecretScrubber(IEnumerable<string> secrets, int minLineLength = 8)
	{
		ArgumentNullException.ThrowIfNull(secrets);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minLineLength);

		HashSet<string> forms = new(StringComparer.Ordinal);
		foreach (string secret in secrets.Where(static secret => !string.IsNullOrWhiteSpace(secret)))
		{
			string unix = secret.Replace("\r\n", "\n", StringComparison.Ordinal);
			string windows = unix.Replace("\n", "\r\n", StringComparison.Ordinal);
			IEnumerable<string> lines = unix.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
				.Where(line => line.Length >= minLineLength);

			foreach (string form in new[] { secret, secret.Trim(), unix, unix.Trim(), windows, windows.Trim() }.Concat(lines))
			{
				_ = forms.Add(form);
				_ = forms.Add(JsonEncodedText.Encode(form).ToString());
				_ = forms.Add(JsonEncodedText.Encode(form, JavaScriptEncoder.UnsafeRelaxedJsonEscaping).ToString());
				_ = forms.Add(Escape(form));
			}
		}

		// The longest first, so that no form is left half taken out
		_forms = [.. forms.OrderByDescending(static form => form.Length)];
		LongestByteCount = _forms.Length == 0 ? 0 : _forms.Max(Encoding.UTF8.GetByteCount);
	}

	/// <summary>Gets the length in characters of the longest text that is taken out.</summary>
	/// <value>Zero when there is no secret.</value>
	public int LongestLength => _forms.Length == 0 ? 0 : _forms[0].Length;

	/// <summary>Gets the length in UTF-8 bytes of the longest text that is taken out.</summary>
	/// <value>Zero when there is no secret.</value>
	public int LongestByteCount { get; }

	/// <summary>Replaces every form of every secret with <c>[redacted]</c>.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The text without the secrets.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="text"/> is <see langword="null"/>.</exception>
	public string Apply(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		foreach (string form in _forms)
		{
			text = text.Replace(form, REDACTED, StringComparison.Ordinal);
		}

		return text;
	}

	// As Python and PowerShell 7 write it, which leaves more characters as they are than the .NET encoders
	private static string Escape(string value) => value
		.Replace("\\", "\\\\", StringComparison.Ordinal)
		.Replace("\"", "\\\"", StringComparison.Ordinal)
		.Replace("\r", "\\r", StringComparison.Ordinal)
		.Replace("\n", "\\n", StringComparison.Ordinal)
		.Replace("\t", "\\t", StringComparison.Ordinal);
}
