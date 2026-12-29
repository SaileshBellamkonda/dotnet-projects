// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// The user name and password method, with a check that the caller gives.
/// </summary>
/// <remarks>
/// <para>
/// The method sends the password in clear text between the SOCKS client and this endpoint.
/// </para>
/// <para>
/// A name or password that is empty or is no UTF-8 is refused without asking the check. The check decides how it compares;
/// it should compare passwords in constant time. The memory it is given is cleared when it returns.
/// </para>
/// <para>
/// A refusal is answered after one second, so that guessing costs time. In an endpoint the second is measured by
/// <see cref="SshSocks5ForwardingOptions.TimeProvider"/>, is part of the time the handshake has, and counts against
/// <see cref="SshSocks5ForwardingOptions.MaximumPendingClients"/>, which bounds how many guesses can run at once.
/// </para>
/// <para>
/// Specification: RFC 1929 sections 2 and 3.
/// </para>
/// </remarks>
public sealed class SshSocks5PasswordAuthenticator : ISshSocks5Authenticator
{
	// RFC 1929: the number of the method, the version of its messages and its two answers.
	private const byte METHOD = 2;
	private const byte VERSION = 1;
	private const byte SUCCESS = 0;
	private const byte FAILURE = 1;

	private static readonly TimeSpan FailureDelay = TimeSpan.FromSeconds(1);
	private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly Func<string, ReadOnlyMemory<char>, CancellationToken, ValueTask<bool>> _verify;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshSocks5PasswordAuthenticator"/> class.
	/// </summary>
	/// <param name="verify">Says whether a user name and password are right.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="verify"/> is <see langword="null"/>.</exception>
	public SshSocks5PasswordAuthenticator(Func<string, ReadOnlyMemory<char>, CancellationToken, ValueTask<bool>> verify)
	{
		ArgumentNullException.ThrowIfNull(verify);
		_verify = verify;
	}

	/// <inheritdoc/>
	public byte Method => METHOD;

	/// <inheritdoc/>
	public ValueTask<bool> AuthenticateAsync(Stream stream, CancellationToken cancellationToken = default) =>
		AuthenticateAsync(stream, TimeProvider.System, cancellationToken);

	// An endpoint has a clock of its own.
	internal async ValueTask<bool> AuthenticateAsync(Stream stream, TimeProvider timeProvider, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(stream);
		byte[] head = await ReadAsync(stream, 2, cancellationToken).ConfigureAwait(false);

		// What follows another version has a form that is not known, so it is not answered either.
		if (head[0] != VERSION)
		{
			return false;
		}

		byte[] user = await ReadAsync(stream, head[1], cancellationToken).ConfigureAwait(false);
		byte[] length = await ReadAsync(stream, 1, cancellationToken).ConfigureAwait(false);
		byte[] password = new byte[length[0]];
		bool accepted;

		try
		{
			await stream.ReadExactlyAsync(password, cancellationToken).ConfigureAwait(false);
			accepted = await CheckAsync(user, password, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(password);
		}

		if (!accepted)
		{
			await Task.Delay(FailureDelay, timeProvider, cancellationToken).ConfigureAwait(false);
		}

		await stream.WriteAsync(new byte[] { VERSION, accepted ? SUCCESS : FAILURE }, cancellationToken).ConfigureAwait(false);

		return accepted;
	}

	private static async ValueTask<byte[]> ReadAsync(Stream stream, int count, CancellationToken cancellationToken)
	{
		byte[] data = new byte[count];
		await stream.ReadExactlyAsync(data, cancellationToken).ConfigureAwait(false);

		return data;
	}

	private async ValueTask<bool> CheckAsync(byte[] user, byte[] password, CancellationToken cancellationToken)
	{
		if (user.Length == 0 || password.Length == 0)
		{
			return false;
		}

		// No password makes more characters than it has octets, so one array is enough and it is the only copy.
		char[] characters = new char[password.Length];

		try
		{
			string name = Strict.GetString(user);
			int count = Strict.GetChars(password, characters);

			return await _verify(name, characters.AsMemory(0, count), cancellationToken).ConfigureAwait(false);
		}
		catch (DecoderFallbackException)
		{
			return false;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(characters.AsSpan()));
		}
	}
}
