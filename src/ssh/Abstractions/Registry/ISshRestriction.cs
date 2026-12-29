// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Algorithms;
using GoldBull.Ssh.Keys;

namespace GoldBull.Ssh.Registry;

/// <summary>
/// Narrows what a client or a server uses to what a security profile allows.
/// </summary>
/// <remarks>
/// <para>
/// A package adds it among the algorithms. The libraries apply it when the registry is made, to everything registered
/// whatever the order of the registrations. A registry under a restriction can then lose items and takes none in.
/// Several restrictions all apply. Every member allows everything unless it is implemented.
/// </para>
/// <para>
/// A <c>Narrow</c> member gives back the item, another to use in its place, or <see langword="null"/> when the profile
/// does not allow it. An item it has narrowed is given back unchanged when it is handed in again.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshRestriction
{
	/// <summary>Gets the name of the profile, for messages.</summary>
	/// <value>A short name that does not change.</value>
	string Name { get; }

	/// <summary>Gets a value indicating whether a client may accept a host key it does not know yet.</summary>
	/// <value><see langword="true"/> unless the profile forbids trust on first use.</value>
	bool AllowsUnknownHostKeys => true;

	/// <summary>Gets a value indicating whether a later key exchange may change a cipher.</summary>
	/// <value><see langword="true"/> unless the profile forbids it.</value>
	bool AllowsCipherChange => true;

	/// <summary>Narrows a key exchange method.</summary>
	/// <param name="algorithm">The method.</param>
	/// <returns>What to use, or <see langword="null"/> for nothing.</returns>
	ISshKeyExchangeAlgorithm? Narrow(ISshKeyExchangeAlgorithm algorithm) => algorithm;

	/// <summary>Narrows a public key algorithm.</summary>
	/// <param name="algorithm">The algorithm.</param>
	/// <returns>What to use, or <see langword="null"/> for nothing.</returns>
	ISshPublicKeyAlgorithm? Narrow(ISshPublicKeyAlgorithm algorithm) => algorithm;

	/// <summary>Narrows a cipher.</summary>
	/// <param name="cipher">The cipher.</param>
	/// <returns>What to use, or <see langword="null"/> for nothing.</returns>
	ISshCipherAlgorithm? Narrow(ISshCipherAlgorithm cipher) => cipher;

	/// <summary>Narrows a MAC algorithm.</summary>
	/// <param name="mac">The MAC algorithm.</param>
	/// <returns>What to use, or <see langword="null"/> for nothing.</returns>
	/// <remarks>The MAC names of a cipher that brings its own are not asked about here.</remarks>
	ISshMacAlgorithm? Narrow(ISshMacAlgorithm mac) => mac;

	/// <summary>Narrows a compression method.</summary>
	/// <param name="compression">The method.</param>
	/// <returns>What to use, or <see langword="null"/> for nothing.</returns>
	ISshCompressionAlgorithm? Narrow(ISshCompressionAlgorithm compression) => compression;

	/// <summary>Narrows a key type.</summary>
	/// <param name="keyType">The key type.</param>
	/// <returns>What to use, or <see langword="null"/> for nothing.</returns>
	ISshKeyType? Narrow(ISshKeyType keyType) => keyType;

	/// <summary>Says whether an authentication method may be used.</summary>
	/// <param name="name">The name of the method, <c>none</c> included.</param>
	/// <returns><see langword="true"/> when it may.</returns>
	bool AllowsAuthenticationMethod(string name) => true;
}
