// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// The secrecy check of this tier: the text an orchestration leaves behind (history, input, output, custom status) must not hold a credential of the worker. Modelled on <c>SecretScan</c> of the
/// rest of the project (Fixtures folder), narrowed to what the hosts of this folder need.
/// </summary>
internal static class ClabSecretScan
{
	/// <summary>The marker of private-key material (every PEM private key header ends with it); no test configures a key, so it may never appear.</summary>
	public const string PRIVATE_KEY_MARKER = "PRIVATE KEY-----";

	/// <summary>Finds the secrets that occur in a text (case-sensitive).</summary>
	/// <param name="text">The text to scan.</param>
	/// <param name="secrets">The secrets to look for; empty entries are ignored.</param>
	/// <returns>The secrets that occur; empty when the text is clean.</returns>
	public static IReadOnlyList<string> Find(string? text, IEnumerable<string> secrets)
	{
		ArgumentNullException.ThrowIfNull(secrets);

		return string.IsNullOrEmpty(text)
			? []
			: [.. secrets.Where(secret => secret.Length > 0 && text.Contains(secret, StringComparison.Ordinal)).Distinct(StringComparer.Ordinal)];
	}

	/// <summary>Fails the test when a text holds a secret. The failure names the secret's position but shows no context, so a failing run does not print the leak twice.</summary>
	/// <param name="what">What was scanned, for the message.</param>
	/// <param name="text">The text to scan.</param>
	/// <param name="secrets">The secrets to look for.</param>
	public static void AssertClean(string what, string? text, IEnumerable<string> secrets)
	{
		IReadOnlyList<string> found = Find(text, secrets);
		if (found.Count > 0)
		{
			Assert.Fail($"{what} contains {found.Count} configured secret(s), first at index {text!.IndexOf(found[0], StringComparison.Ordinal)}.");
		}
	}
}
