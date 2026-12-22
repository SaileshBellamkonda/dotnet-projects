// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Keys;

namespace GoldBull.Ssh.Registry;

/// <summary>
/// The algorithms and key types one client or server can use.
/// </summary>
/// <remarks>
/// <para>
/// Each client and server has a registry of its own, so what one adds or removes is never seen by another. Nothing is
/// registered globally. That scope is our design; the specification below is for the lists and their order.
/// </para>
/// <para>
/// Specification: RFC 4253 section 7.1.
/// </para>
/// </remarks>
public interface ISshRegistry
{
	/// <summary>Gets the key exchange methods.</summary>
	/// <value>In order of preference.</value>
	ISshRegistryList<ISshKeyExchangeAlgorithm> KeyExchanges { get; }

	/// <summary>Gets the public key algorithms, for host keys and for user authentication.</summary>
	/// <value>In order of preference.</value>
	ISshRegistryList<ISshPublicKeyAlgorithm> PublicKeyAlgorithms { get; }

	/// <summary>Gets the ciphers.</summary>
	/// <value>In order of preference.</value>
	ISshRegistryList<ISshCipherAlgorithm> Ciphers { get; }

	/// <summary>Gets the MAC algorithms.</summary>
	/// <value>In order of preference.</value>
	ISshRegistryList<ISshMacAlgorithm> Macs { get; }

	/// <summary>Gets the compression methods.</summary>
	/// <value>In order of preference.</value>
	ISshRegistryList<ISshCompressionAlgorithm> Compressions { get; }

	/// <summary>Gets the key types that keys can be read as.</summary>
	/// <value>By key type name; the order has no meaning.</value>
	ISshRegistryList<ISshKeyType> KeyTypes { get; }

	/// <summary>Gets what a security profile allows of the client or server this registry belongs to.</summary>
	/// <value><see langword="null"/> without a profile.</value>
	ISshRestriction? Restriction => null;
}
