// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Configuration;

/// <summary>
/// Turns the text a device printed for its configuration into the snapshot the client returns: the hash of the unredacted text, and the text with its secrets masked until masking changes nothing more.
/// </summary>
/// <remarks>
/// <para>
/// The hash is taken first, over the normalized text exactly as the device printed it, so it does not depend on the redaction. It is a plain SHA-256, or an HMAC-SHA256 when the caller asked for a keyed hash
/// (<see cref="ConfigRetrievalOptions.KeyedHash"/>); in the second case no plain digest is computed at all. The normalization is done by the <see cref="ConfigNormalizer"/> the caller passes, which is the one the container
/// registers (it follows the volatile-line rules that a plugin added, see <see cref="ConfigBuilderExtensions.AddVolatileLineRule"/>). The normalizer has no part in the redaction: the client passes the redaction that it made from the
/// rules of its container and the patterns of its credential domain (<see cref="ConfigRedaction"/>) as <c>redactor</c>.
/// </para>
/// <para>
/// Redaction repeats until a pass changes nothing, at most <see cref="MAX_REDACTION_PASSES"/> passes: a rule can mask a token that another rule anchors on, which can expose a second secret on the next pass,
/// and text that is still being changed has not been shown to be free of secrets. The redactor already masks a line that does not settle whole, so a result that is still unstable here means the
/// redactor itself is wrong; the snapshot then fails closed with a fixed message instead of returning text that may be partly redacted. The message never carries a line of the device.
/// </para>
/// </remarks>
internal static class ConfigSnapshotBuilder
{
	/// <summary>The most passes of redaction a snapshot is given to settle.</summary>
	internal const int MAX_REDACTION_PASSES = 4;

	/// <summary>The message of the failure of a redaction that does not settle: fixed text, never device text. Only the making of a snapshot reports it; a session that redacts its output masks the text instead of failing.</summary>
	internal const string UNSTABLE_REDACTION_MESSAGE =
		"The configuration could not be redacted to a stable result within the allowed number of passes, so no snapshot was made. Nothing of the configuration is part of this message.";

	/// <summary>Builds the snapshot of a configuration.</summary>
	/// <param name="text">The configuration as the device printed it.</param>
	/// <param name="source">The configuration that was read.</param>
	/// <param name="deviceType">The device type of the session, which selects the normalization of the hash.</param>
	/// <param name="redact">Whether secrets are masked in the text of the snapshot.</param>
	/// <param name="secretLinePatterns">The additional secret line patterns, or <see langword="null"/> for none.</param>
	/// <param name="retrieval">The retrieval options of the call, or <see langword="null"/> for the defaults.</param>
	/// <param name="normalizer">The normalizer that prepares the text for the hash.</param>
	/// <param name="redactor">The function that makes one redaction pass, normally <see cref="ConfigRedaction.Redact"/> of the client, or <see langword="null"/> for the built-in rules only. A test substitutes one that does not settle.</param>
	/// <returns>The snapshot.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="text"/>, <paramref name="deviceType"/> or <paramref name="normalizer"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">The keyed hash is switched on without a usable key, or a key is set while it is off; or a secret line pattern is not a valid regular expression.</exception>
	/// <exception cref="DeviceConfigException">Redaction did not settle; the message is fixed text.</exception>
	internal static ConfigSnapshot Create(
		string text,
		ConfigSource source,
		string deviceType,
		bool redact,
		IEnumerable<string>? secretLinePatterns,
		ConfigRetrievalOptions? retrieval,
		ConfigNormalizer normalizer,
		Func<string, IEnumerable<string>?, string>? redactor = null)
	{
		ArgumentNullException.ThrowIfNull(text);
		ArgumentNullException.ThrowIfNull(deviceType);
		ArgumentNullException.ThrowIfNull(normalizer);
		retrieval?.ThrowIfHashKeyInvalid();

		bool keyed = retrieval is { KeyedHash: true };
		string hash = keyed
			? ConfigHash.ComputeKeyedNormalized(text, retrieval!.HashKey.Span, deviceType, normalizer)
			: ConfigHash.ComputeNormalized(text, deviceType, normalizer);

		return new ConfigSnapshot
		{
			Text = redact ? RedactUntilStable(text, secretLinePatterns, redactor) : text,
			Sha256 = hash,
			Source = source,
			IsRedacted = redact,
			DeviceType = deviceType,
			IsKeyedHash = keyed,
		};
	}

	/// <summary>Masks the secrets of a text, pass after pass, until a pass changes nothing.</summary>
	/// <param name="text">The configuration.</param>
	/// <param name="secretLinePatterns">The additional secret line patterns, or <see langword="null"/> for none.</param>
	/// <param name="redactor">The function that makes one pass, or <see langword="null"/> for the redaction that has every built-in rule in force.</param>
	/// <returns>The text after the last pass, which is the text of the pass before it.</returns>
	/// <exception cref="DeviceConfigException">The text was still changing after <see cref="MAX_REDACTION_PASSES"/> passes; the message is fixed text.</exception>
	internal static string RedactUntilStable(string text, IEnumerable<string>? secretLinePatterns, Func<string, IEnumerable<string>?, string>? redactor = null)
	{
		ArgumentNullException.ThrowIfNull(text);

		Func<string, IEnumerable<string>?, string> pass = redactor ?? ConfigRedaction.Default.Redact;
		string current = text;
		for (int attempt = 0; attempt < MAX_REDACTION_PASSES; attempt++)
		{
			string next = pass(current, secretLinePatterns);
			if (string.Equals(next, current, StringComparison.Ordinal))
			{
				return current;
			}

			current = next;
		}

		throw new DeviceConfigException(UNSTABLE_REDACTION_MESSAGE)
		{
			FailureKind = NetTillerFailureKind.Unknown,
			IsRetriable = false,
			DeviceStateImpact = DeviceStateImpact.None,
		};
	}
}
