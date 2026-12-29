// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.Ssh.Automation;

/// <summary>What one script received and sent, bounded, and without any secret that was sent.</summary>
/// <remarks>
/// <para>
/// A peer may send back what it was sent. Masking it in place cannot be relied on, as control functions can stand
/// between the characters, so a transcript in which a secret shows again is left out as a whole.
/// </para>
/// <para>Specification: RFC 5424 section 8.2.</para>
/// </remarks>
internal sealed class SshAutomationTranscript(int limit, IReadOnlyCollection<string> secrets)
{
	public const string MASK = "***";
	private const string LEFT_OUT = "[left out: the output repeated a secret]";

	// The shortest start of a secret at the end of the output that counts as the secret showing.
	private const int PARTIAL = 4;

	private readonly StringBuilder _text = new();
	private readonly Dictionary<object, string> _tails = [];
	private bool _repeated;

	// Received text of one stream, as it arrived or with the control functions removed.
	public void Watch(object stream, string received)
	{
		if (secrets.Count == 0)
		{
			return;
		}

		string tail = _tails.GetValueOrDefault(stream, string.Empty) + received;
		int longest = 0;

		foreach (string secret in secrets)
		{
			_repeated |= tail.Contains(secret, StringComparison.Ordinal);
			longest = Math.Max(longest, secret.Length);
		}

		_tails[stream] = tail.Length > longest ? tail[^longest..] : tail;
	}

	public void Add(string text)
	{
		_text.Append(SshTerminalText.Escape(text));

		if (_text.Length > limit)
		{
			_text.Remove(0, _text.Length - limit);
		}
	}

	public override string ToString() => _repeated || _tails.Values.Any(EndsWithPartOfASecret) ? LEFT_OUT : _text.ToString();

	private bool EndsWithPartOfASecret(string tail) =>
		secrets.Any(secret => Enumerable.Range(PARTIAL, Math.Max(0, secret.Length - PARTIAL))
			.Any(length => tail.EndsWith(secret[..length], StringComparison.Ordinal)));
}
