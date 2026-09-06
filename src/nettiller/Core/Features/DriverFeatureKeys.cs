// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The keys under which the data attached to a driver is recorded on the platform-data seam of the feature log.
/// </summary>
/// <remarks>
/// <para>
/// The seam holds several kinds of item, so a key starts with the kind, a dot, and the names that identify the item: <c>alias.acme_legacy</c>, <c>command-set.acme</c>, <c>extension.acme_os.port-state</c> and
/// <c>signature.acme_os.1a2b3c4d</c>, where the last part is a fingerprint of the signature. A key longer than a name may be is cut and ends in a fingerprint of the whole key (32 bits, so two items share a key only if their keys collide in the fingerprint as well as in the first characters).
/// </para>
/// </remarks>
internal static class DriverFeatureKeys
{
	private const int MAX_LENGTH = 64;

	private const int FINGERPRINT_LENGTH = 8;

	private const uint FNV_OFFSET = 2166136261;

	private const uint FNV_PRIME = 16777619;

	/// <summary>Gets the key of an alias.</summary>
	/// <param name="alias">The alias.</param>
	/// <returns>The key.</returns>
	internal static string Alias(string alias) => Compose("alias", alias);

	/// <summary>Gets the key of a file-transfer command set.</summary>
	/// <param name="name">The name of the command set.</param>
	/// <returns>The key.</returns>
	internal static string CommandSet(string name) => Compose("command-set", name);

	/// <summary>Gets the key of a platform extension.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="key">The key of the extension.</param>
	/// <returns>The key.</returns>
	internal static string Extension(string platform, string key) => Compose("extension", platform, key);

	/// <summary>Gets the key of a detection signature.</summary>
	/// <param name="platform">The platform.</param>
	/// <param name="signature">The signature.</param>
	/// <returns>The key.</returns>
	internal static string Signature(string platform, DetectionSignature signature)
	{
		ArgumentNullException.ThrowIfNull(signature);

		return Compose("signature", platform, Fingerprint($"{signature.Source}|{signature.Command}|{signature.Pattern}|{(int)signature.Options}|{signature.Priority}"));
	}

	private static string Compose(string kind, params ReadOnlySpan<string> parts)
	{
		string key = kind + "." + string.Join('.', parts);
		if (key.Length <= MAX_LENGTH)
		{
			return key;
		}

		return key[..(MAX_LENGTH - FINGERPRINT_LENGTH - 1)] + "-" + Fingerprint(key);
	}

	/// <summary>Gets the fingerprint of a text: FNV-1a over the UTF-16 code units, which is stable across runs, as a key that appears in a log must be, and is no security boundary.</summary>
	/// <param name="text">The text.</param>
	/// <returns>Eight lower-case hexadecimal digits.</returns>
	internal static string Fingerprint(string text)
	{
		uint hash = FNV_OFFSET;
		foreach (char character in text)
		{
			hash = unchecked((hash ^ character) * FNV_PRIME);
		}

		return hash.ToString("x8", CultureInfo.InvariantCulture);
	}
}
