// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Text;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The messages and fields the GSS-API methods share.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4462 sections 3, 4 and 7.3.
/// </para>
/// </remarks>
internal static class SshGssMessages
{
	internal const byte RESPONSE = 60;
	internal const byte TOKEN = 61;
	internal const byte EXCHANGE_COMPLETE = 63;
	internal const byte ERROR = 64;
	internal const byte ERROR_TOKEN = 65;
	internal const byte INTEGRITY_CODE = 66;

	internal static bool IsSpnego(ReadOnlySpan<byte> mechanismOid) =>
		mechanismOid.SequenceEqual((ReadOnlySpan<byte>)[0x06, 0x06, 0x2B, 0x06, 0x01, 0x05, 0x05, 0x02]);

	/// <summary>Encodes one string field.</summary>
	internal static byte[] Field(ReadOnlySpan<byte> value)
	{
		ArrayBufferWriter<byte> output = new(value.Length + sizeof(uint));
		new SshDataWriter(output).WriteString(value);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Reads a body that is exactly one string field.</summary>
	internal static byte[] ReadField(ReadOnlyMemory<byte> body)
	{
		SshDataReader reader = new(body.Span);
		byte[] value = reader.ReadString().ToArray();

		return reader.Remaining == 0 ? value : throw Violation("A message has bytes after its field.");
	}

	/// <summary>Encodes the fields of an error message, which authentication and key exchange share.</summary>
	internal static byte[] Error(SshGssError error)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteUInt32(error.MajorStatus);
		writer.WriteUInt32(error.MinorStatus);
		writer.WriteString(error.Message);
		writer.WriteString(string.Empty);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Encodes what the integrity code of an authentication method covers.</summary>
	internal static byte[] Covered(ISshAuthenticationContext context, string methodName)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(context.SessionId.Span);
		writer.WriteByte(SshMessageNumbers.USERAUTH_REQUEST);
		writer.WriteString(context.UserName);
		writer.WriteString(context.ServiceName);
		writer.WriteString(methodName);

		return output.WrittenSpan.ToArray();
	}

	/// <summary>Lets the principal of an established context in as the user the local policy names.</summary>
	internal static async ValueTask<SshServerAuthenticationResult> AcceptAsync(
		ISshGssPrincipalMapper mapper,
		ISshGssContext context,
		string requestedUserName,
		CancellationToken cancellationToken)
	{
		if (context.PeerName is not string principal)
		{
			return new SshServerAuthenticationResult();
		}

		string? user = await mapper.MapAsync(principal, requestedUserName, cancellationToken).ConfigureAwait(false);

		return user is { Length: > 0 } && (requestedUserName.Length == 0 || user == requestedUserName)
			? new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted, UserName = user }
			: new SshServerAuthenticationResult();
	}

	internal static SshException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };
}
