// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>How the handshake with a client of the endpoint ended.</summary>
/// <remarks>Specification: RFC 9110 sections 9.3.6 and 11.7.</remarks>
/// <param name="Status">The status that refuses the client; 0 with a target serves it, 0 without one says nothing.</param>
/// <param name="Target">Where the tunnel is to go.</param>
/// <param name="Early">What the client sent after its header section, which belongs to the tunnel.</param>
/// <param name="Challenge">The challenge that goes with status 407.</param>
/// <param name="Unauthenticated">Whether the client gave credentials that were refused.</param>
internal readonly record struct SshHttpConnectOutcome(
	int Status = 0,
	SshForwardingEndpoint? Target = null,
	ReadOnlyMemory<byte> Early = default,
	string? Challenge = null,
	bool Unauthenticated = false);

/// <summary>
/// The request of a client, which is not trusted: its header section has a bound, and it is judged before anything is
/// opened for it.
/// </summary>
/// <remarks>Specification: RFC 9110 sections 9.3.6 and 11.7; RFC 9112 section 2.</remarks>
internal static class SshHttpConnectHandshake
{
	private const int FIRST_BUFFER = 1024;
	private const int BAD_REQUEST = 400;
	private const int FORBIDDEN = 403;
	private const int PROXY_AUTHENTICATION_REQUIRED = 407;
	private const int HEADER_TOO_LARGE = 431;
	private const int INTERNAL_ERROR = 500;

	// A wrong guess is answered late, so that guessing costs time.
	private static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(1);

	public static async Task<SshHttpConnectOutcome> ReadAsync(
		Stream stream,
		SshHttpConnectSettings settings,
		CancellationToken cancellationToken)
	{
		(int status, ReadOnlyMemory<byte> section, ReadOnlyMemory<byte> early) =
			await SectionAsync(stream, settings.MaximumRequestHeaderLength, cancellationToken).ConfigureAwait(false);

		if (section.IsEmpty)
		{
			return new(status);
		}

		SshHttpConnectRequest request = SshHttpConnectRequest.Parse(section.Span);

		// It may hold the credentials.
		CryptographicOperations.ZeroMemory(MemoryMarshal.AsMemory(section).Span);

		if (request.Status != 0)
		{
			return new(request.Status);
		}

		if (settings.Authenticator is ISshHttpConnectAuthenticator authenticator
			&& !await authenticator.AuthenticateAsync(request.Authorization, cancellationToken).ConfigureAwait(false))
		{
			// A client that sent none has guessed nothing: it asks which scheme to use.
			if (request.Authorization is not null)
			{
				await Task.Delay(FailureDelay, settings.TimeProvider, cancellationToken).ConfigureAwait(false);
			}

			string challenge = authenticator.Challenge;

			return SshHttpConnectSettings.IsFieldValue(challenge)
				? new(PROXY_AUTHENTICATION_REQUIRED, Challenge: challenge, Unauthenticated: request.Authorization is not null)
				: new(INTERNAL_ERROR);
		}

		return settings.Allows(request.Target) ? new(Target: request.Target, Early: early) : new(FORBIDDEN);
	}

	// The header section without the empty line, and what was read after it. A section that is empty comes with the
	// status that refuses the client, or 0 when it closed.
	private static async Task<(int Status, ReadOnlyMemory<byte> Section, ReadOnlyMemory<byte> Early)> SectionAsync(
		Stream stream,
		int most,
		CancellationToken cancellationToken)
	{
		byte[] data = new byte[Math.Min(FIRST_BUFFER, most)];
		int length = 0;
		int scanned = 0;

		while (true)
		{
			if (length == data.Length)
			{
				if (length == most)
				{
					CryptographicOperations.ZeroMemory(data);

					return (HEADER_TOO_LARGE, default, default);
				}

				// Not Array.Resize, which would leave the credentials behind in the old array.
				byte[] larger = new byte[Math.Min(data.Length * 2, most)];
				data.CopyTo(larger, 0);
				CryptographicOperations.ZeroMemory(data);
				data = larger;
			}

			int read = await stream.ReadAsync(data.AsMemory(length), cancellationToken).ConfigureAwait(false);

			if (read == 0)
			{
				return default;
			}

			length += read;

			for (; scanned < length; scanned++)
			{
				byte octet = data[scanned];

				// A CR or LF on its own ends a line for one reader and not for another.
				if ((scanned > 0 && data[scanned - 1] == '\r') != (octet == '\n'))
				{
					CryptographicOperations.ZeroMemory(data);

					return (BAD_REQUEST, default, default);
				}

				// One empty line may come before the request.
				int start = data.AsSpan(0, length).StartsWith("\r\n"u8) ? 2 : 0;

				if (octet == '\n' && scanned - 3 > start && data[scanned - 2] == '\n')
				{
					return (0, data.AsMemory(start, scanned - 3 - start), data.AsMemory(scanned + 1, length - scanned - 1));
				}
			}
		}
	}
}
