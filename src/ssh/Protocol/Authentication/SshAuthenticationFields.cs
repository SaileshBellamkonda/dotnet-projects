// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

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
	public static byte[] PublicKey(SshPublicKeyFields fields)
	{
		ArgumentNullException.ThrowIfNull(fields);
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteBoolean(fields.Signature is not null);
		writer.WriteString(fields.Algorithm);
		writer.WriteString(fields.PublicKey.Span);

		if (fields.Signature is ReadOnlyMemory<byte> signature)
		{
			writer.WriteString(signature.Span);
		}

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads the fields of a <c>publickey</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>The algorithm, the key and, in a signed request, the signature.</returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshPublicKeyFields ParsePublicKey(ReadOnlySpan<byte> fields)
	{
		SshDataReader reader = new(fields);
		bool signed = reader.ReadBoolean();
		string algorithm = reader.ReadName();
		byte[] publicKey = reader.ReadString().ToArray();
		ReadOnlyMemory<byte>? signature = null;

		if (signed)
		{
			signature = reader.ReadString().ToArray();
		}

		SshAuthenticationText.RequireEnd(reader.Remaining);

		return new SshPublicKeyFields { Algorithm = algorithm, PublicKey = publicKey, Signature = signature };
	}

	/// <summary>Builds the fields of a <c>password</c> request, with the passwords in UTF-8.</summary>
	/// <param name="fields">The password and, in a change request, the new one.</param>
	/// <returns>The method fields, which hold the passwords; the caller clears them.</returns>
	public static byte[] Password(SshPasswordFields fields)
	{
		ArgumentNullException.ThrowIfNull(fields);
		ReadOnlySpan<char> password = fields.Password.Span;
		ReadOnlySpan<char> newPassword = fields.NewPassword is ReadOnlyMemory<char> value ? value.Span : default;
		int length = checked(1 + SshAuthenticationText.Length(password)
			+ (fields.NewPassword is null ? 0 : SshAuthenticationText.Length(newPassword)));

		// The passwords are written once, into an array of exactly their size, which the caller clears.
		byte[] output = GC.AllocateArray<byte>(length, pinned: true);
		output[0] = fields.NewPassword is null ? (byte)0 : (byte)1;
		int written = 1 + SshAuthenticationText.Write(password, output.AsSpan(1));

		if (fields.NewPassword is not null)
		{
			SshAuthenticationText.Write(newPassword, output.AsSpan(written));
		}

		return output;
	}

	/// <summary>Reads the fields of a <c>password</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>
	/// The passwords, or <see langword="null"/> when one of them is not UTF-8; such a request is answered with a failure
	/// and nothing is compared.
	/// </returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshPasswordFields? ParsePassword(ReadOnlySpan<byte> fields)
	{
		SshDataReader reader = new(fields);
		bool change = reader.ReadBoolean();
		ReadOnlySpan<byte> first = reader.ReadString();
		ReadOnlySpan<byte> second = change ? reader.ReadString() : default;
		SshAuthenticationText.RequireEnd(reader.Remaining);
		char[]? password = SshAuthenticationText.TryDecodeSecret(first);

		if (password is null)
		{
			return null;
		}

		if (!change)
		{
			return new SshPasswordFields { Password = password };
		}

		char[]? newPassword = SshAuthenticationText.TryDecodeSecret(second);

		if (newPassword is null)
		{
			Array.Clear(password);

			return null;
		}

		return new SshPasswordFields { Password = password, NewPassword = new ReadOnlyMemory<char>(newPassword) };
	}

	/// <summary>Builds the fields of a <c>hostbased</c> request.</summary>
	/// <param name="fields">The host key, the names and the signature.</param>
	/// <returns>The method fields.</returns>
	public static byte[] HostBased(SshHostBasedFields fields)
	{
		ArgumentNullException.ThrowIfNull(fields);
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		WriteHost(ref writer, fields);
		writer.WriteString(fields.Signature.Span);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads the fields of a <c>hostbased</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>The host key, the names and the signature.</returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshHostBasedFields ParseHostBased(ReadOnlySpan<byte> fields)
	{
		SshDataReader reader = new(fields);
		SshHostBasedFields read = new()
		{
			Algorithm = reader.ReadName(),
			HostKey = reader.ReadString().ToArray(),
			ClientHostName = reader.ReadText(),
			ClientUserName = reader.ReadText(),
			Signature = reader.ReadString().ToArray(),
		};
		SshAuthenticationText.RequireEnd(reader.Remaining);

		return read;
	}

	/// <summary>Builds the fields of a <c>keyboard-interactive</c> request.</summary>
	/// <param name="submethods">The submethods the user configured.</param>
	/// <param name="languageTag">The language tag, which is deprecated and best left empty.</param>
	/// <returns>The method fields.</returns>
	public static byte[] KeyboardInteractive(string submethods = "", string languageTag = "")
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(languageTag);
		writer.WriteString(submethods);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads the fields of a <c>keyboard-interactive</c> request.</summary>
	/// <param name="fields">The method fields.</param>
	/// <returns>The language tag and the submethods.</returns>
	/// <exception cref="SshException">Thrown when the fields are not well formed.</exception>
	public static SshKeyboardInteractiveFields ParseKeyboardInteractive(ReadOnlySpan<byte> fields)
	{
		SshDataReader reader = new(fields);
		SshKeyboardInteractiveFields read = new() { LanguageTag = reader.ReadText(), Submethods = reader.ReadText() };
		SshAuthenticationText.RequireEnd(reader.Remaining);

		return read;
	}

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
		ReadOnlySpan<byte> publicKey)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		WriteSignedHead(ref writer, sessionId, userName, serviceName, "publickey");
		writer.WriteBoolean(true);
		writer.WriteString(algorithm);
		writer.WriteString(publicKey);

		return output.WrittenSpan.ToArray();
	}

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
		SshHostBasedFields fields)
	{
		ArgumentNullException.ThrowIfNull(fields);
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		WriteSignedHead(ref writer, sessionId, userName, serviceName, "hostbased");
		WriteHost(ref writer, fields);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Writes what every signed request starts with: the session, then the request up to its method name.</summary>
	private static void WriteSignedHead(ref SshDataWriter writer, ReadOnlySpan<byte> sessionId, string userName, string serviceName, string methodName)
	{
		writer.WriteString(sessionId);
		writer.WriteByte(SshMessageNumbers.USERAUTH_REQUEST);
		writer.WriteString(userName);
		writer.WriteString(serviceName);
		writer.WriteString(methodName);
	}

	private static void WriteHost(ref SshDataWriter writer, SshHostBasedFields fields)
	{
		writer.WriteString(fields.Algorithm);
		writer.WriteString(fields.HostKey.Span);
		writer.WriteString(fields.ClientHostName);
		writer.WriteString(fields.ClientUserName);
	}
}
