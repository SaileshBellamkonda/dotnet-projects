// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Authentication;

/// <summary>
/// The messages of the <c>ssh-userauth</c> service.
/// </summary>
/// <remarks>
/// <para>
/// Every Parse method reads a message that a peer sent. It throws <see cref="SshException"/> with
/// <see cref="SshDisconnectReason.ProtocolError"/> when the number is another one, a field goes beyond the data, a count
/// promises more items than the data can hold or bytes are left over, and it does so before anything of a declared size
/// is allocated.
/// </para>
/// <para>
/// The numbers 60 to 79 mean what the method of the outstanding request says, so the caller knows which method is
/// running before it reads one.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5 to 8; RFC 4256 sections 3 and 5.
/// </para>
/// </remarks>
public static class SshAuthenticationMessages
{
	/// <summary>Builds SSH_MSG_USERAUTH_REQUEST.</summary>
	/// <param name="request">The request.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or its user name is <see langword="null"/>.</exception>
	public static SshMessage Request(SshAuthenticationRequest request) => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_REQUEST. The fields of the method are not read.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The request.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed request.</exception>
	public static SshAuthenticationRequest ParseRequest(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_FAILURE.</summary>
	/// <param name="methods">The methods that can continue.</param>
	/// <param name="partialSuccess">Whether the request succeeded and more is needed.</param>
	/// <returns>The message.</returns>
	public static SshMessage Failure(IReadOnlyList<string> methods, bool partialSuccess) => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_FAILURE.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The failure.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed failure.</exception>
	public static SshAuthenticationFailure ParseFailure(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_SUCCESS.</summary>
	/// <returns>The message.</returns>
	public static SshMessage Success() => throw new NotImplementedException();

	/// <summary>Checks SSH_MSG_USERAUTH_SUCCESS, which has no fields.</summary>
	/// <param name="message">The message.</param>
	/// <exception cref="SshException">Thrown when the message is not a success without fields.</exception>
	public static void ParseSuccess(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_BANNER.</summary>
	/// <param name="message">The text, with lines separated by CR LF.</param>
	/// <param name="languageTag">The language of the text.</param>
	/// <returns>The message.</returns>
	public static SshMessage Banner(string message, string languageTag = "") => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_BANNER.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The banner.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed banner.</exception>
	public static SshAuthenticationBanner ParseBanner(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_PK_OK.</summary>
	/// <param name="algorithm">The algorithm of the query.</param>
	/// <param name="publicKey">The key blob of the query.</param>
	/// <returns>The message.</returns>
	public static SshMessage PublicKeyAccepted(string algorithm, ReadOnlyMemory<byte> publicKey) => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_PK_OK.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The algorithm and the key, without a signature.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed answer to a query.</exception>
	public static SshPublicKeyFields ParsePublicKeyAccepted(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_PASSWD_CHANGEREQ.</summary>
	/// <param name="prompt">The text to show the user.</param>
	/// <param name="languageTag">The language of the text.</param>
	/// <returns>The message.</returns>
	public static SshMessage PasswordChangeRequest(string prompt, string languageTag = "") => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_PASSWD_CHANGEREQ.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The request for a new password.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed change request.</exception>
	public static SshPasswordChangeRequest ParsePasswordChangeRequest(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_INFO_REQUEST.</summary>
	/// <param name="round">The name, the instruction and the prompts.</param>
	/// <param name="languageTag">The language tag, which is deprecated and best left empty.</param>
	/// <returns>The message.</returns>
	/// <exception cref="ArgumentException">Thrown when a prompt is empty.</exception>
	public static SshMessage InformationRequest(SshPromptRound round, string languageTag = "") => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_INFO_REQUEST.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The round of prompts. Its texts are untrusted.</returns>
	/// <exception cref="SshException">Thrown when the message is not well formed or a prompt is empty.</exception>
	public static SshPromptRound ParseInformationRequest(SshMessage message) => throw new NotImplementedException();

	/// <summary>Builds SSH_MSG_USERAUTH_INFO_RESPONSE.</summary>
	/// <param name="responses">The answers in the order of the prompts. The caller clears them.</param>
	/// <returns>The message, which holds the answers.</returns>
	public static SshMessage InformationResponse(IReadOnlyList<char[]> responses) => throw new NotImplementedException();

	/// <summary>Reads SSH_MSG_USERAUTH_INFO_RESPONSE.</summary>
	/// <param name="message">The message.</param>
	/// <returns>The answers in order. The caller clears them.</returns>
	/// <exception cref="SshException">Thrown when the message is not a well-formed response.</exception>
	public static IReadOnlyList<char[]> ParseInformationResponse(SshMessage message) => throw new NotImplementedException();
}
