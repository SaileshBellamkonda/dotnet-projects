// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Tunnels.HttpConnect;

/// <summary>
/// The <c>Basic</c> scheme, with a check that the caller gives.
/// </summary>
/// <remarks>
/// <para>
/// The scheme sends the password in a form that anyone who reads the connection can decode.
/// </para>
/// <para>
/// Credentials that are no base64 of <c>name:password</c> in UTF-8, or hold a control character, are refused without
/// asking the check. The check decides how it compares; it should compare passwords in constant time. The memory it is
/// given is cleared when it returns.
/// </para>
/// <para>
/// Specification: RFC 7617 section 2.
/// </para>
/// </remarks>
public sealed class SshHttpConnectBasicAuthenticator : ISshHttpConnectAuthenticator
{
	private const string SCHEME = "Basic ";

	private static readonly UTF8Encoding Strict = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

	private readonly Func<string, ReadOnlyMemory<char>, CancellationToken, ValueTask<bool>> _verify;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshHttpConnectBasicAuthenticator"/> class.
	/// </summary>
	/// <param name="realm">The realm the challenge names.</param>
	/// <param name="verify">Says whether a user name and password are right.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when an argument is <see langword="null"/>, or the realm holds a character that is not printable US-ASCII.
	/// </exception>
	public SshHttpConnectBasicAuthenticator(string realm, Func<string, ReadOnlyMemory<char>, CancellationToken, ValueTask<bool>> verify)
	{
		ArgumentNullException.ThrowIfNull(realm);
		ArgumentNullException.ThrowIfNull(verify);

		if (realm.AsSpan().ContainsAnyExceptInRange(' ', '~'))
		{
			throw new ArgumentException("The realm must be printable US-ASCII.", nameof(realm));
		}

		string quoted = realm.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal);
		Challenge = $"Basic realm=\"{quoted}\", charset=\"UTF-8\"";
		_verify = verify;
	}

	/// <inheritdoc/>
	public string Challenge { get; }

	/// <inheritdoc/>
	public async ValueTask<bool> AuthenticateAsync(string? authorization, CancellationToken cancellationToken = default)
	{
		if (authorization is null || !authorization.StartsWith(SCHEME, StringComparison.OrdinalIgnoreCase))
		{
			return false;
		}

		ReadOnlyMemory<char> encoded = authorization.AsMemory(SCHEME.Length).Trim(' ');
		byte[] octets = new byte[encoded.Length];
		char[] characters = new char[encoded.Length];

		try
		{
			if (!Convert.TryFromBase64Chars(encoded.Span, octets, out int length))
			{
				return false;
			}

			// The first colon ends the name, so a name has none; the password may.
			int count = Strict.GetChars(octets.AsSpan(0, length), characters);
			int colon = characters.AsSpan(0, count).IndexOf(':');

			if (colon < 0 || HoldsControl(characters.AsSpan(0, count)))
			{
				return false;
			}

			string user = new(characters, 0, colon);

			return await _verify(user, characters.AsMemory(colon + 1, count - colon - 1), cancellationToken).ConfigureAwait(false);
		}
		catch (DecoderFallbackException)
		{
			return false;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(octets);
			CryptographicOperations.ZeroMemory(MemoryMarshal.AsBytes(characters.AsSpan()));
		}
	}

	private static bool HoldsControl(ReadOnlySpan<char> text)
	{
		foreach (char character in text)
		{
			if (char.IsControl(character))
			{
				return true;
			}
		}

		return false;
	}
}
