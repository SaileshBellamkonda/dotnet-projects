// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.BouncyCastleAlgorithms;

/// <summary>
/// The verbs of the sample.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public static class BouncyCastleBuilderExtensions
{
	private const string Owner = "GoldBull.Ssh.BouncyCastleAlgorithms";
	private const int BuiltForContract = 1;

	/// <summary>Adds every algorithm of the sample.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddBouncyCastleAlgorithms(this ISshAlgorithmsBuilder scope) =>
		scope
			.AddCurve25519KeyExchange()
			.AddGroup14KeyExchange()
			.AddEd25519()
			.AddChaCha20Poly1305();

	/// <summary>Adds <c>curve25519-sha256</c>.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddCurve25519KeyExchange(this ISshAlgorithmsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, Owner, BuiltForContract);
		return scope.AddKeyExchange(Owner, new Curve25519Sha256KeyExchange());
	}

	/// <summary>Adds <c>diffie-hellman-group14-sha256</c>.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddGroup14KeyExchange(this ISshAlgorithmsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, Owner, BuiltForContract);
		return scope.AddKeyExchange(Owner, new Group14Sha256KeyExchange());
	}

	/// <summary>Adds the <c>ssh-ed25519</c> key type and its signature algorithm.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddEd25519(this ISshAlgorithmsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, Owner, BuiltForContract);
		return scope
			.AddKeyType(Owner, new Ed25519KeyType())
			.AddPublicKeyAlgorithm(Owner, new Ed25519PublicKeyAlgorithm());
	}

	/// <summary>Adds the cipher as <c>chacha20-poly1305</c> and as <c>chacha20-poly1305@openssh.com</c>.</summary>
	/// <param name="scope">The scope.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddChaCha20Poly1305(this ISshAlgorithmsBuilder scope)
	{
		SshFeatureOperations.RequireContract(scope, Owner, BuiltForContract);
		return scope
			.AddCipher(Owner, new ChaCha20Poly1305Cipher("chacha20-poly1305"))
			.AddCipher(Owner, new ChaCha20Poly1305Cipher("chacha20-poly1305@openssh.com"));
	}
}
