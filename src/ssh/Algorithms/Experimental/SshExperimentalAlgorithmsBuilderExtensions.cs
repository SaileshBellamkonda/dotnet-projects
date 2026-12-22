// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Algorithms.Experimental;

/// <summary>
/// Turns the draft algorithms on. Referencing the package adds nothing on its own.
/// </summary>
/// <remarks>
/// <para>
/// Each verb adds after the algorithms already there, so the default hybrids stay preferred. An algorithm the
/// <see cref="ISshPostQuantumPlatform"/> does not support is left out.
/// </para>
/// <para>
/// Specification: draft-sfluhrer-ssh-mldsa-08 section 3; draft-ietf-sshm-composite-sigs-01 section 4.1;
/// draft-harrison-sshm-mlkem-04 section 3.1.
/// </para>
/// </remarks>
public static class SshExperimentalAlgorithmsBuilderExtensions
{
	/// <summary>Adds the ML-DSA public key algorithms and key types.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddMlDsa(this ISshAlgorithmsBuilder scope, string owner) => throw new NotImplementedException();

	/// <summary>
	/// Adds the composite public key algorithm and key type. With the certificate package its
	/// <c>ssh-mldsa87-p384-cert</c> certificates are read too, and a verifier takes them once its trust names that type.
	/// </summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddCompositeSignatures(this ISshAlgorithmsBuilder scope, string owner) => throw new NotImplementedException();

	/// <summary>Adds the key exchange methods that use ML-KEM alone.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that adds them.</param>
	/// <returns><paramref name="scope"/>.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is <see langword="null"/> or the owner is blank.</exception>
	public static ISshAlgorithmsBuilder AddPureMlKem(this ISshAlgorithmsBuilder scope, string owner) => throw new NotImplementedException();
}
