// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms;

/// <summary>
/// A MAC algorithm for use with a cipher that does not authenticate.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4253 section 6.4.
/// </para>
/// </remarks>
public interface ISshMacAlgorithm : ISshAlgorithm
{
	/// <summary>Gets the length of the key.</summary>
	/// <value>In bytes.</value>
	int KeyLength { get; }

	/// <summary>Gets the length of the tag that is sent.</summary>
	/// <value>In bytes.</value>
	int TagLength { get; }

	/// <summary>Gets a value that indicates whether the tag covers the encrypted packet.</summary>
	/// <value>
	/// <see langword="false"/> as in RFC 4253, where the tag covers the packet before encryption.
	/// <see langword="true"/> for encrypt then authenticate: the length field is sent in clear, the rest is encrypted,
	/// and the tag covers both as sent. No specification the libraries follow defines this second arrangement: it is our
	/// design, for a MAC a plug-in supplies, and no built-in uses it.
	/// </value>
	bool EncryptThenMac { get; }

	/// <summary>Creates the object that protects one direction.</summary>
	/// <param name="key">
	/// The key, <see cref="KeyLength"/> bytes. It is valid only during the call: the new object copies what it needs
	/// and zeroes its copy when disposed, and the caller zeroes its own.
	/// </param>
	/// <returns>A new object, which the caller owns and disposes.</returns>
	ISshMac Create(ReadOnlySpan<byte> key);
}
