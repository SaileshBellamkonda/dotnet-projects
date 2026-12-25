// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Client.Authentication;

namespace GoldBull.Ssh.Authentication.Kem;

/// <summary>
/// Authenticates a client with decapsulation keys, by the <c>publickey-kem</c> method.
/// </summary>
/// <remarks>
/// <para>
/// A challenge is answered only when it repeats the algorithm and the key of the request and its ciphertext has the
/// length of the algorithm. A server that accepts the request without a challenge ends the connection. To allow no other
/// method, name this one in <see cref="SshClientAuthenticationOptions.AllowedMethods"/>. The method runs only on a
/// transport that has authenticated the server, and under a security profile it offers no key, because no profile
/// names these algorithms.
/// </para>
/// <para>
/// Specification: draft-liu-sshm-kem-userauth-00 sections 4 and 6.
/// </para>
/// </remarks>
public sealed class SshKemAuthenticationMethod : ISshClientAuthenticationMethod
{
	private readonly ISshKemPrivateKey[] _keys;

	/// <summary>Creates the method.</summary>
	/// <param name="keys">The keys, tried in their order, which the caller owns.</param>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="keys"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when there is no key or one of them is <see langword="null"/>.</exception>
	public SshKemAuthenticationMethod(params IReadOnlyList<ISshKemPrivateKey> keys)
	{
		ArgumentNullException.ThrowIfNull(keys);
		_keys = [.. keys];

		if (_keys.Length == 0 || _keys.Contains(null))
		{
			throw new ArgumentException("There is at least one key and none is null.", nameof(keys));
		}
	}

	/// <inheritdoc/>
	public string Name => SshKemAlgorithmNames.METHOD;

	/// <inheritdoc/>
	public SshTransportProtections RequiredProtection => SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(SshKemMessages.CHALLENGE, SentByServer: true, MaximumCount: 1),
		new(SshKemMessages.RESPONSE, SentByServer: false, MaximumCount: 1),
	];

	/// <inheritdoc/>
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if ((context.Protection & RequiredProtection) != RequiredProtection)
		{
			return;
		}

		foreach (ISshKemPrivateKey key in _keys)
		{
			cancellationToken.ThrowIfCancellationRequested();

			if (SshKemParameterSet.Find(key.Algorithm) is not { } set || !context.AllowsKey(set.Algorithm, key.PublicKey.Blob))
			{
				continue;
			}

			SshAuthenticationReply reply = await TryAsync(context, key, set, cancellationToken).ConfigureAwait(false);

			if (reply.Status != SshAuthenticationStatus.Failure || !reply.RemainingMethods.Contains(Name))
			{
				return;
			}
		}
	}

	// One request, and the response to its challenge when the server sends one.
	private static async ValueTask<SshAuthenticationReply> TryAsync(
		ISshClientAuthenticationContext context,
		ISshKemPrivateKey key,
		SshKemParameterSet set,
		CancellationToken cancellationToken)
	{
		ReadOnlyMemory<byte> blob = key.PublicKey.Blob.ToArray();
		byte[] fields = SshKemMessages.WriteRequestFields(set.Algorithm, blob.Span);
		await context.SendRequestAsync(fields, cancellationToken).ConfigureAwait(false);
		SshAuthenticationReply reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		if (reply.Status == SshAuthenticationStatus.Failure)
		{
			return reply;
		}

		// Nothing has been proved yet, so a server that lets the client in here has not followed the method.
		if (reply.Status != SshAuthenticationStatus.MethodMessage || reply.Message.Number != SshKemMessages.CHALLENGE)
		{
			throw SshKemMessages.Violation("The server answered the request without a challenge.");
		}

		ReadOnlyMemory<byte> challenge = reply.Message.Body.ToArray();
		(string algorithm, byte[] repeated, byte[] ciphertext) = SshKemMessages.ReadChallenge(challenge.Span);

		if (algorithm != set.Algorithm || !blob.Span.SequenceEqual(repeated) || ciphertext.Length != set.Set.CiphertextSizeInBytes)
		{
			throw new SshException("The challenge does not fit the request, so it is not answered.");
		}

		byte[] secret = new byte[SshKemMessages.SECRET_LENGTH];
		byte[] confirmation;

		try
		{
			await key.DecapsulateAsync(ciphertext, secret, cancellationToken).ConfigureAwait(false);
			confirmation = SshKemMessages.Confirm(
				secret, context.SessionId.Span, context.UserName, context.ServiceName, fields, challenge.Span);
		}
		catch (CryptographicException exception)
		{
			throw new SshException("The ciphertext of the challenge could not be opened.", exception);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(secret);
		}

		await context.SendAsync(SshKemMessages.WriteResponse(confirmation), cancellationToken).ConfigureAwait(false);
		reply = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		return reply.Status == SshAuthenticationStatus.MethodMessage
			? throw SshKemMessages.Violation("The server answered the response with a message of the method.")
			: reply;
	}
}
