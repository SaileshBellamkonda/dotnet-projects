// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// The verb of the sample.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class BouncyCastleBuilderExtensions
{
	private const string OWNER = "GoldBull.Ssh.BouncyCastleAlgorithms";
	private const int BUILT_FOR_CONTRACT = 1;

	/// <summary>Adds the cipher as <c>chacha20-poly1305</c> and as <c>chacha20-poly1305@openssh.com</c>.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddChaCha20Poly1305(this ISshAlgorithmsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, OWNER, BUILT_FOR_CONTRACT);
		return scope
			.AddCipher(OWNER, new ChaCha20Poly1305Cipher("chacha20-poly1305"))
			.AddCipher(OWNER, new ChaCha20Poly1305Cipher("chacha20-poly1305@openssh.com"));
	}
}
