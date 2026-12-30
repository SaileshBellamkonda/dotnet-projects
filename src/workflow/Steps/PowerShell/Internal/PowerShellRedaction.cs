// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.PowerShell.Internal;

/// <summary>Takes the secrets a step knows out of the text a script wrote, and cuts it to its cap afterwards.</summary>
internal sealed class PowerShellRedaction
{
	private const string REDACTED = "[redacted]";

	// Lines shorter than this of a secret with several lines would take ordinary words out
	private const int MIN_LINE_LENGTH = 8;

	private readonly string[] _forms;

	/// <summary>Initializes a new instance of the <see cref="PowerShellRedaction"/> class.</summary>
	/// <param name="secrets">The secret values.</param>
	public PowerShellRedaction(IEnumerable<string> secrets)
	{
		HashSet<string> forms = new(StringComparer.Ordinal);
		foreach (string secret in secrets)
		{
			string unix = secret.Replace("\r\n", "\n", StringComparison.Ordinal);
			foreach (string form in (string[])[secret, secret.Trim(), unix])
			{
				_ = forms.Add(form);
			}

			foreach (string line in unix.Split('\n').Select(static line => line.Trim()).Where(static line => line.Length >= MIN_LINE_LENGTH))
			{
				_ = forms.Add(line);
			}
		}

		// The longest first, so that no form is left half taken out
		_forms = [.. forms.Where(static form => !string.IsNullOrWhiteSpace(form)).OrderByDescending(static form => form.Length)];
		LongestLength = _forms.Length == 0 ? 0 : _forms[0].Length;
	}

	/// <summary>Gets the length of the longest form, by which the wrapper has to read past the cap.</summary>
	public int LongestLength { get; }

	/// <summary>Redacts and then cuts one text.</summary>
	/// <remarks>A secret that is whole in the text is replaced before anything is dropped, so that dropping never leaves the start of one.</remarks>
	/// <param name="text">The text of the wrapper.</param>
	/// <param name="cut">Whether the wrapper cut it, so that its end can hold part of a secret.</param>
	/// <param name="more">Redacts what else is known, such as the secrets of a connection.</param>
	/// <param name="maxLength">The cap.</param>
	/// <returns>The text and whether it was cut.</returns>
	public (string Text, bool Cut) Apply(string text, bool cut, Func<string, string> more, int maxLength)
	{
		int length = text.Length;
		foreach (string form in _forms)
		{
			text = text.Replace(form, REDACTED, StringComparison.Ordinal);
		}

		text = more(text);
		if (cut)
		{
			// The end can hold part of a secret. A replacement longer than what it replaced moves that part further from the end
			text = text[..Math.Max(0, text.Length - LongestLength - Math.Max(0, text.Length - length))];
		}

		if (text.Length <= maxLength)
		{
			return (text, cut);
		}

		int kept = char.IsHighSurrogate(text[maxLength - 1]) ? maxLength - 1 : maxLength;
		return (text[..kept], true);
	}
}
