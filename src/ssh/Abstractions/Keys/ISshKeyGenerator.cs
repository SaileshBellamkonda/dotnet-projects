// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Keys;

/// <summary>
/// Makes new private keys. A key type that can make keys of its kind implements it besides <see cref="ISshKeyType"/>.
/// </summary>
/// <remarks>
/// <para>
/// Command-line tools and other callers test a registered key type for this contract before they offer to generate a
/// key. An implementation is safe to call from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4253 section 6.6.
/// </para>
/// </remarks>
public interface ISshKeyGenerator
{
	/// <summary>Makes a new private key.</summary>
	/// <param name="size">
	/// The size in bits for a key type that has several, such as RSA; <see langword="null"/> for the default of the type.
	/// A type with one size accepts <see langword="null"/> only.
	/// </param>
	/// <returns>The key, which the caller disposes.</returns>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the type does not offer the size.</exception>
	ISshPrivateKey Generate(int? size = null);
}
