// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Legacy;

/// <summary>
/// Adds the legacy algorithms to a client or a server. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// These algorithms are weak and are here for peers that have nothing else. They are offered after the algorithms
/// already there. RC4 is not among them and never is.
/// </para>
/// <para>
/// Specification: RFC 4253 sections 6.3, 6.4 and 6.6; RFC 8332 section 3.3; RFC 9142 section 1.2.3.
/// </para>
/// </remarks>
public static class SshLegacyAlgorithmsBuilderExtensions
{
	/// <summary>Adds every algorithm of <see cref="SshLegacyAlgorithmNames"/>.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	/// <remarks>
	/// Besides the ciphers, MAC algorithms and public key algorithms, it adds the <c>ssh-dss</c> key type and accepts
	/// RSA keys of 1024 bits and more instead of 2048. A client then signs with <c>ssh-rsa</c> for a server that takes
	/// nothing else.
	/// </remarks>
	public static ISshAlgorithmsBuilder AddLegacyAlgorithms(this ISshAlgorithmsBuilder scope, string owner) =>
		throw new NotImplementedException();
}
