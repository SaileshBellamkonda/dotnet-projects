// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// The redaction of one client: the built-in rules, which are always in force, the stateful rules and the line expressions that were added to the service collection of its container, and the secret line patterns of its credential domain.
/// </summary>
/// <remarks>
/// <para>
/// The container makes the part that every credential domain shares from its rule registry when it creates a client (<see cref="ConfigRuleRegistry.CreateRedaction"/>), and the client adds the patterns of its domain as they are when it is made
/// (<see cref="WithHostPatterns"/>). The instance does not change afterwards, so a rule or a pattern that is added later, or a pattern that is taken out of the options later, changes nothing. It does not depend on the <see cref="ConfigNormalizer"/>:
/// a normalizer that the host registered itself takes no rule out of it.
/// </para>
/// <para>
/// What keeps the result safe whatever the rules say is part of <see cref="ConfigRedactor"/>: private key blocks, a line that is too long to be scanned, a line that keeps changing, a stateful rule that does more than mask and a pattern
/// that times out are masked there.
/// </para>
/// </remarks>
/// <param name="statefulRules">The stateful secret-line rules, or <see langword="null"/> for none.</param>
/// <param name="expressions">The line expressions, compiled and in the order they are applied, or <see langword="null"/> for none.</param>
internal sealed class ConfigRedaction(IReadOnlyList<StatefulSecretLineRule>? statefulRules = null, IReadOnlyList<Regex>? expressions = null)
{
	/// <summary>Gets the redaction that has the built-in rules only, for the text that belongs to no container.</summary>
	/// <value>A shared instance.</value>
	internal static ConfigRedaction Default { get; } = new();

	/// <summary>Gets the stateful secret-line rules.</summary>
	/// <value>The rules, in the order they were added.</value>
	internal IReadOnlyList<StatefulSecretLineRule> StatefulRules { get; } = statefulRules ?? [];

	/// <summary>Gets the line expressions that run after the built-in and the stateful rules.</summary>
	/// <value>The expressions, in the order they are applied: those of the patterns of the credential domain first.</value>
	internal IReadOnlyList<Regex> Expressions { get; } = expressions ?? [];

	/// <summary>Makes the redaction that also applies the secret line patterns of a credential domain, ahead of the expressions of this one.</summary>
	/// <param name="hostPatterns">The patterns as they are now; the list is not kept. Blank entries are ignored.</param>
	/// <returns>The new redaction.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="hostPatterns"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A pattern is not a valid regular expression.</exception>
	internal ConfigRedaction WithHostPatterns(IReadOnlyList<string> hostPatterns)
	{
		ArgumentNullException.ThrowIfNull(hostPatterns);

		return hostPatterns.Count == 0 ? this : new ConfigRedaction(StatefulRules, [.. ConfigRedactor.CompileExtras(hostPatterns), .. Expressions]);
	}

	/// <summary>Masks the secrets of device text that is handed to a caller: the redaction of a configuration snapshot, repeated until a pass changes nothing, with every line that holds a character or sequence that can rewrite what is shown masked whole as well.</summary>
	/// <param name="text">The text.</param>
	/// <returns>The redacted text; <paramref name="text"/> itself when nothing needed masking.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="DeviceConfigException">The redaction did not settle; the message is fixed text and carries nothing of the device.</exception>
	internal string RedactOutput(string text)
	{
		ArgumentNullException.ThrowIfNull(text);

		return text.Length == 0 ? text : ConfigSnapshotBuilder.RedactUntilStable(text, secretLinePatterns: null, RedactShown);
	}

	/// <summary>Masks the secrets in a text with the built-in rules and the rules of this instance.</summary>
	/// <param name="text">The text.</param>
	/// <param name="extraPatterns">Further line patterns for this call, applied ahead of the expressions of this instance, or <see langword="null"/> for none. Blank entries are ignored.</param>
	/// <returns>The text with secret values replaced by <see cref="ConfigRedactor.MASK"/>; the same instance when nothing needed masking.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">A further pattern is not a valid regular expression.</exception>
	internal string Redact(string text, IEnumerable<string>? extraPatterns) => Apply(text, extraPatterns, maskUnsafeControls: false);

	// One pass over the output that a session hands to its caller: what a sequence that rewrites the line hides cannot be read back from it, so such a line is masked whole.
	private string RedactShown(string text, IEnumerable<string>? extraPatterns) => Apply(text, extraPatterns, maskUnsafeControls: true);

	private string Apply(string text, IEnumerable<string>? extraPatterns, bool maskUnsafeControls) =>
		ConfigRedactor.RedactWith(text, extraPatterns is null ? Expressions : [.. ConfigRedactor.CompileExtras(extraPatterns), .. Expressions], StatefulRules, maskUnsafeControls: maskUnsafeControls);
}
