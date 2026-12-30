// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>Replaces what the connection knows as secret, and the secret variables of a template, which the connection does not know.</summary>
internal sealed class AnsibleRedaction(IEnumerable<string> variables, IConnectionRedaction? connection = null)
{
	private const string REDACTED = "[redacted]";

	// Shorter lines, such as a brace of a JSON key file, are in any output and tell nothing
	private const int SHORTEST_LINE = 4;

	// The longest first, so that no part of a longer value is left. Each is also looked for as it is written inside a JSON text.
	private readonly string[] _values =
	[
		.. variables.Where(static value => value.Length > 0)
			.SelectMany(Lines)
			.SelectMany(static value => new[] { value, JsonEncodedText.Encode(value).ToString(), Escaped(value) })
			.Distinct(StringComparer.Ordinal).OrderByDescending(static value => value.Length),
	];

	// A key is printed line by line, indented or with other line ends, so each line of it is a secret too
	private static IEnumerable<string> Lines(string value) =>
		value.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
			.Where(static line => line.Length >= SHORTEST_LINE)
			.Prepend(value);

	/// <summary>Gets the length of the longest form of a secret variable.</summary>
	public int Longest => _values.Length == 0 ? 0 : _values[0].Length;

	public AnsibleRedaction With(IConnectionRedaction redaction) => new(_values, redaction);

	/// <summary>Adds secret variables, keeping what the connection knows.</summary>
	public AnsibleRedaction Also(IEnumerable<string> variables) => new(_values.Concat(variables), connection);

	public string Redact(string text)
	{
		string result = connection?.Redact(text) ?? text;
		foreach (string value in _values)
		{
			result = result.Replace(value, REDACTED, StringComparison.Ordinal);
		}

		return result;
	}

	// As Python and the controller write it, which leaves more characters as they are than the default encoder
	private static string Escaped(string value) =>
		value.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal).Replace("\n", "\\n", StringComparison.Ordinal);
}
