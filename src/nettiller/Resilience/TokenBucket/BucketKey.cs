// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Resilience.TokenBucket;

/// <summary>
/// The key of a bucket: the credential domain, the site, the device and the endpoint protocol.
/// </summary>
/// <remarks>
/// <para>
/// The device and the site are names of machines and places, so their case does not tell two apart; the name of a credential domain is a key of the container and is exact. The device is the identity of the target as the client resolved it (the device key, else <c>host:port</c>),
/// so the same machine reached by its name, by its address, under an alias or under another device key has a key, and so a bucket, for each of them.
/// </para>
/// </remarks>
/// <param name="Domain">The credential domain, or <see langword="null"/> for the default one.</param>
/// <param name="Site">The site, or <see langword="null"/> for a device that has none.</param>
/// <param name="Device">The identity of the device.</param>
/// <param name="Protocol">The endpoint protocol, or <see langword="null"/> (the default) for the command line.</param>
internal readonly record struct BucketKey(string? Domain, string? Site, string Device, string? Protocol = null)
{
	/// <summary>Tells whether another key names the same credential domain (exactly), site and device (without regard to case) and protocol (exactly).</summary>
	/// <param name="other">The other key.</param>
	/// <returns><see langword="true"/> when the keys name the same bucket.</returns>
	public bool Equals(BucketKey other) =>
		string.Equals(Domain, other.Domain, StringComparison.Ordinal)
		&& string.Equals(Site, other.Site, StringComparison.OrdinalIgnoreCase)
		&& string.Equals(Device, other.Device, StringComparison.OrdinalIgnoreCase)
		&& string.Equals(Protocol, other.Protocol, StringComparison.Ordinal);

	/// <summary>Gets a hash code that agrees with <see cref="Equals(BucketKey)"/>.</summary>
	/// <returns>The hash code.</returns>
	public override int GetHashCode() =>
		HashCode.Combine(
			Domain?.GetHashCode(StringComparison.Ordinal) ?? 0,
			Site?.GetHashCode(StringComparison.OrdinalIgnoreCase) ?? 0,
			Device.GetHashCode(StringComparison.OrdinalIgnoreCase),
			Protocol?.GetHashCode(StringComparison.Ordinal) ?? 0);
}
