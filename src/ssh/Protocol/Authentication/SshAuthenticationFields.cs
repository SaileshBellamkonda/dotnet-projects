// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>
/// The method fields of SSH_MSG_USERAUTH_REQUEST for the methods of the specifications, and the data a key signs.
/// </summary>
/// <remarks>
/// <para>
/// Every Parse method reads fields that a peer sent and throws <see cref="SshException"/> with
/// <see cref="SshDisconnectReason.ProtocolError"/> when a field goes beyond the data or bytes are left over.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 7 to 9; RFC 4256 section 3.1.
/// </para>
/// </remarks>
public static class SshAuthenticationFields
{
	/// <summary>Builds the fields of a <c>publickey</c> request: a query without a signature, or a signed request.</summary>
	/// <param name="fields">The algorithm, the key and the signature.</param>
	/// <returns>The method fields.</returns>
	public static byte[] PublicKey(SshPublicKeyFields fields) => throw new NotImplementedException();

	/// <summary>Reads the fields of a <c>publickey</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>The algorithm, the key and, in a signed request, the signature.</returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshPublicKeyFields ParsePublicKey(ReadOnlySpan<byte> fields) => throw new NotImplementedException();

	/// <summary>Builds the fields of a <c>password</c> request, with the passwords in UTF-8.</summary>
	/// <param name="fields">The password and, in a change request, the new one.</param>
	/// <returns>The method fields, which hold the passwords; the caller clears them.</returns>
	public static byte[] Password(SshPasswordFields fields) => throw new NotImplementedException();

	/// <summary>Reads the fields of a <c>password</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>
	/// The passwords, or <see langword="null"/> when one of them is not UTF-8; such a request is answered with a failure
	/// and nothing is compared.
	/// </returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshPasswordFields? ParsePassword(ReadOnlySpan<byte> fields) => throw new NotImplementedException();

	/// <summary>Builds the fields of a <c>hostbased</c> request.</summary>
	/// <param name="fields">The host key, the names and the signature.</param>
	/// <returns>The method fields.</returns>
	public static byte[] HostBased(SshHostBasedFields fields) => throw new NotImplementedException();

	/// <summary>Reads the fields of a <c>hostbased</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>The host key, the names and the signature.</returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshHostBasedFields ParseHostBased(ReadOnlySpan<byte> fields) => throw new NotImplementedException();

	/// <summary>Builds the fields of a <c>keyboard-interactive</c> request.</summary>
	/// <param name="submethods">The submethods the user configured.</param>
	/// <param name="languageTag">The language tag, which is deprecated and best left empty.</param>
	/// <returns>The method fields.</returns>
	public static byte[] KeyboardInteractive(string submethods = "", string languageTag = "") => throw new NotImplementedException();

	/// <summary>Reads the fields of a <c>keyboard-interactive</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>The language tag and the submethods.</returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshKeyboardInteractiveFields ParseKeyboardInteractive(ReadOnlySpan<byte> fields) => throw new NotImplementedException();

	/// <summary>Builds the data a user key signs for a <c>publickey</c> request.</summary>
	/// <param name="sessionId">The session identifier.</param>
	/// <param name="userName">The user of the request.</param>
	/// <param name="serviceName">The service of the request.</param>
	/// <param name="algorithm">The signature algorithm.</param>
	/// <param name="publicKey">The public key blob.</param>
	/// <returns>The data to sign or to verify.</returns>
	public static byte[] PublicKeySignedData(
		ReadOnlySpan<byte> sessionId,
		string userName,
		string serviceName,
		string algorithm,
		ReadOnlySpan<byte> publicKey) => throw new NotImplementedException();

	/// <summary>Builds the data a client host key signs for a <c>hostbased</c> request.</summary>
	/// <param name="sessionId">The session identifier.</param>
	/// <param name="userName">The user of the request.</param>
	/// <param name="serviceName">The service of the request.</param>
	/// <param name="fields">The fields of the request; the signature is not part of the data.</param>
	/// <returns>The data to sign or to verify.</returns>
	public static byte[] HostBasedSignedData(
		ReadOnlySpan<byte> sessionId,
		string userName,
		string serviceName,
		SshHostBasedFields fields) => throw new NotImplementedException();
}
