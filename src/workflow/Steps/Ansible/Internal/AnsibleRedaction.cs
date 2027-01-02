// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Ansible.Internal;

/// <summary>Replaces what the connection knows as secret, and the secret variables of a template, which the connection does not know.</summary>
internal sealed class AnsibleRedaction(IEnumerable<string> variables, IConnectionRedaction? connection = null)
{
	// Shorter lines, such as a brace of a JSON key file, are in any output and tell nothing
	private const int SHORTEST_LINE = 4;

	private readonly string[] _variables = [.. variables];

	private SecretScrubber Scrubber => field ??= new SecretScrubber(_variables, SHORTEST_LINE);

	/// <summary>Gets the length of the longest form of a secret variable.</summary>
	public int Longest => Scrubber.LongestLength;

	public AnsibleRedaction With(IConnectionRedaction redaction) => new(_variables, redaction);

	/// <summary>Adds secret variables, keeping what the connection knows.</summary>
	public AnsibleRedaction Also(IEnumerable<string> variables) => new(_variables.Concat(variables), connection);

	public string Redact(string text) => Scrubber.Apply(connection?.Redact(text) ?? text);
}
