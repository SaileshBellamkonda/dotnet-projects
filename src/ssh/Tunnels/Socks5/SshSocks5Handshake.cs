// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>How the handshake with a client of the endpoint ended.</summary>
/// <remarks>Specification: RFC 1928 sections 3 to 6.</remarks>
/// <param name="Target">The place to connect to, or <see langword="null"/> when the client is not served.</param>
/// <param name="Reply">The reply that says why it is not served, when one is owed.</param>
/// <param name="Answered">Whether something was sent that the client has to get before the connection closes.</param>
/// <param name="Unauthenticated">Whether the client did not pass the method that was chosen.</param>
internal readonly record struct SshSocks5Outcome(
	SshForwardingEndpoint? Target = null,
	byte? Reply = null,
	bool Answered = false,
	bool Unauthenticated = false);

/// <summary>
/// The greeting, authentication and request of a client, which is not trusted: everything is read by a length that has a
/// bound, and nothing is read past a message.
/// </summary>
/// <remarks>Specification: RFC 1928 sections 3 to 6.</remarks>
internal static class SshSocks5Handshake
{
	public const byte VERSION = 5;
	public const byte SUCCEEDED = 0;
	public const byte GENERAL_FAILURE = 1;
	public const byte NOT_ALLOWED = 2;
	public const byte CONNECTION_REFUSED = 5;

	private const byte COMMAND_NOT_SUPPORTED = 7;
	private const byte ADDRESS_TYPE_NOT_SUPPORTED = 8;
	private const byte NO_AUTHENTICATION = 0;
	private const byte NO_ACCEPTABLE_METHOD = 0xff;
	private const byte CONNECT = 1;
	private const byte IPV4 = 1;
	private const byte DOMAIN_NAME = 3;
	private const byte IPV6 = 4;

	/// <summary>Reads what a client asks for, having run the method it has to pass.</summary>
	public static async Task<SshSocks5Outcome> ReadAsync(
		Stream stream,
		IReadOnlyList<ISshSocks5Authenticator> authenticators,
		TimeProvider timeProvider,
		CancellationToken cancellationToken)
	{
		if (await OctetAsync(stream, cancellationToken).ConfigureAwait(false) != VERSION)
		{
			return default;
		}

		int count = await OctetAsync(stream, cancellationToken).ConfigureAwait(false);

		if (count == 0)
		{
			return default;
		}

		byte[] offered = await BytesAsync(stream, count, cancellationToken).ConfigureAwait(false);

		// A client that has to authenticate is never served without it, whatever it offers.
		// Gap FWD-G5.
		ISshSocks5Authenticator? chosen = authenticators.FirstOrDefault(method => offered.Contains(method.Method));
		byte selected = authenticators.Count == 0
			? offered.Contains(NO_AUTHENTICATION) ? NO_AUTHENTICATION : NO_ACCEPTABLE_METHOD
			: chosen?.Method ?? NO_ACCEPTABLE_METHOD;
		await stream.WriteAsync(new byte[] { VERSION, selected }, cancellationToken).ConfigureAwait(false);

		if (selected == NO_ACCEPTABLE_METHOD)
		{
			return new SshSocks5Outcome(Answered: true, Unauthenticated: true);
		}

		if (chosen is not null && !await AuthenticateAsync(chosen, stream, timeProvider, cancellationToken).ConfigureAwait(false))
		{
			return new SshSocks5Outcome(Answered: true, Unauthenticated: true);
		}

		return await RequestAsync(stream, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Writes a reply. The address bound for a channel is not known, so none is named.</summary>
	public static ValueTask ReplyAsync(Stream stream, byte reply, CancellationToken cancellationToken) =>
		stream.WriteAsync(new byte[] { VERSION, reply, 0, IPV4, 0, 0, 0, 0, 0, 0 }, cancellationToken);

	private static async Task<SshSocks5Outcome> RequestAsync(Stream stream, CancellationToken cancellationToken)
	{
		byte[] head = await BytesAsync(stream, 4, cancellationToken).ConfigureAwait(false);

		if (head[0] != VERSION || head[2] != 0)
		{
			return default;
		}

		byte type = head[3];

		if (type is not (IPV4 or DOMAIN_NAME or IPV6))
		{
			return Refused(ADDRESS_TYPE_NOT_SUPPORTED);
		}

		int length = type switch
		{
			IPV4 => 4,
			IPV6 => 16,
			_ => await OctetAsync(stream, cancellationToken).ConfigureAwait(false),
		};
		byte[] address = await BytesAsync(stream, length, cancellationToken).ConfigureAwait(false);
		byte[] port = await BytesAsync(stream, 2, cancellationToken).ConfigureAwait(false);
		int number = (port[0] << 8) | port[1];

		if (head[1] != CONNECT)
		{
			return Refused(COMMAND_NOT_SUPPORTED);
		}

		// A name is passed on as it is, so only what can be a name is taken.
		if (number == 0 || (type == DOMAIN_NAME && (address.Length == 0 || address.AsSpan().ContainsAnyExceptInRange((byte)0x20, (byte)0x7e))))
		{
			return Refused(GENERAL_FAILURE);
		}

		string host = type == DOMAIN_NAME ? Encoding.ASCII.GetString(address) : new IPAddress(address).ToString();

		return new SshSocks5Outcome(Target: new SshForwardingEndpoint(host, number));
	}

	private static ValueTask<bool> AuthenticateAsync(
		ISshSocks5Authenticator method,
		Stream stream,
		TimeProvider timeProvider,
		CancellationToken cancellationToken) =>
		method is SshSocks5PasswordAuthenticator password
			? password.AuthenticateAsync(stream, timeProvider, cancellationToken)
			: method.AuthenticateAsync(stream, cancellationToken);

	private static SshSocks5Outcome Refused(byte reply) => new(Reply: reply, Answered: true);

	private static async ValueTask<byte> OctetAsync(Stream stream, CancellationToken cancellationToken) =>
		(await BytesAsync(stream, 1, cancellationToken).ConfigureAwait(false))[0];

	// Never more than 255 octets at once: every length that a client gives is one octet.
	private static async ValueTask<byte[]> BytesAsync(Stream stream, int count, CancellationToken cancellationToken)
	{
		byte[] data = new byte[count];
		await stream.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);

		return data;
	}
}
