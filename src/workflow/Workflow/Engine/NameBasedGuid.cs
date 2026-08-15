// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Engine;

/// <summary>
/// Derives an RFC 4122 version-5 (name-based, SHA-1) GUID from a namespace and a name.
/// </summary>
/// <remarks>
/// The algorithm is the standard RFC 4122 version-5 derivation and must never change. A workflow that has
/// already run and recorded GUIDs in its history must derive the <em>same</em> ones when replayed.
/// </remarks>
internal static class NameBasedGuid
{
	private const int SHA1_DIGEST_LENGTH = 20;

	/// <summary>Derives a deterministic GUID.</summary>
	/// <param name="namespaceId">The namespace the name is interpreted within.</param>
	/// <param name="name">The name to derive from.</param>
	/// <returns>The derived GUID — the same one, always, for the same inputs.</returns>
	/// <exception cref="ArgumentException"><paramref name="name"/> is <see langword="null"/> or empty.</exception>
	public static Guid Create(Guid namespaceId, string name)
	{
		ArgumentException.ThrowIfNullOrEmpty(name);

		Span<byte> namespaceBytes = stackalloc byte[16];
		namespaceId.TryWriteBytes(namespaceBytes);
		ReverseFieldOrder(namespaceBytes);

		byte[] nameBytes = Encoding.UTF8.GetBytes(name);
		byte[] hashInput = new byte[namespaceBytes.Length + nameBytes.Length];
		namespaceBytes.CopyTo(hashInput);
		nameBytes.CopyTo(hashInput.AsSpan(namespaceBytes.Length));

		Span<byte> digest = stackalloc byte[SHA1_DIGEST_LENGTH];
#pragma warning disable CA5350 // SHA-1 is mandated by the RFC 4122 §4.3 version-5 UUID algorithm, not used for cryptographic security.
		SHA1.HashData(hashInput, digest);
#pragma warning restore CA5350

		Span<byte> guidBytes = digest[..16];
		guidBytes[6] = (byte)((guidBytes[6] & 0x0F) | (5 << 4)); // RFC 4122 version 5 (name-based, SHA-1)
		guidBytes[8] = (byte)((guidBytes[8] & 0x3F) | 0x80); // RFC 4122 variant
		ReverseFieldOrder(guidBytes);

		return new Guid(guidBytes);
	}

	private static void ReverseFieldOrder(Span<byte> guidBytes)
	{
		guidBytes[..4].Reverse();
		guidBytes.Slice(4, 2).Reverse();
		guidBytes.Slice(6, 2).Reverse();
	}
}
