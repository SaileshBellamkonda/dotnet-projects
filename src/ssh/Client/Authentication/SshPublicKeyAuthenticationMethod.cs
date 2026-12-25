// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using GoldBull.Ssh.Protocol.Authentication;

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The <c>publickey</c> method of a client, over signers that hold the keys.
/// </summary>
/// <remarks>
/// <para>
/// The keys are tried in the order of the signers, one request at a time. The server is asked about a key before it is
/// signed with, and an answer that names another algorithm or key ends the connection. No private key is read: a signer
/// gets the data and the algorithm name and returns the signature.
/// </para>
/// <para>
/// An RSA key signs with the SHA-2 names the server lists in <c>server-sig-algs</c>, the SHA-512 one first, and with
/// that one when the server lists none. <c>ssh-rsa</c> signs with SHA-1 and is never used.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7; RFC 8308 section 3.1; RFC 8332 sections 3.2 and 3.3.
/// </para>
/// </remarks>
public sealed class SshPublicKeyAuthenticationMethod : ISshComparableAuthenticationMethod
{
	private const string SERVER_SIGNATURE_ALGORITHMS = "server-sig-algs";

	private readonly ISshSigner[] _signers;

	/// <summary>
	/// Initializes a new instance of the <see cref="SshPublicKeyAuthenticationMethod"/> class.
	/// </summary>
	/// <param name="signers">The keys, in the order they are tried. The caller keeps owning them.</param>
	/// <exception cref="ArgumentException">Thrown when there is no signer or one is <see langword="null"/>.</exception>
	public SshPublicKeyAuthenticationMethod(params IReadOnlyList<ISshSigner> signers)
	{
		ArgumentNullException.ThrowIfNull(signers);
		_signers = [.. signers];

		if (_signers.Length == 0 || _signers.Contains(null))
		{
			throw new ArgumentException("There is at least one signer and none is null.", nameof(signers));
		}
	}

	/// <inheritdoc/>
	public string Name => "publickey";

	/// <inheritdoc/>
	/// <remarks>The public keys of the signers, in their order. A certificate is part of the public key it comes with.</remarks>
	public ReadOnlyMemory<byte> CredentialIdentity
	{
		get
		{
			ArrayBufferWriter<byte> identity = new();
			SshDataWriter writer = new(identity);

			foreach (ISshSigner signer in _signers)
			{
				writer.WriteString(signer.PublicKey.Blob.Span);
			}

			return identity.WrittenMemory;
		}
	}

	/// <inheritdoc/>
	/// <value>A server that proved a host key the client accepted: a signature is made for no other.</value>
	public SshTransportProtections RequiredProtection => SshTransportProtections.ServerAuthentication;

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
		[new(SshMessageNumbers.AUTHENTICATION_METHOD_FIRST, SentByServer: true, MaximumCount: 1)];

	/// <inheritdoc/>
	/// <exception cref="SshAuthenticationException">Thrown when no key was accepted and a signer failed.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A signer is a plug-in; a key it cannot sign with is passed over.")]
	public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		if ((context.Protection & RequiredProtection) != RequiredProtection)
		{
			return;
		}

		string[]? accepted = context.PeerExtensions.TryGetValue(SERVER_SIGNATURE_ALGORITHMS, out ReadOnlyMemory<byte> value)
			? Encoding.ASCII.GetString(value.Span).Split(',')
			: null;
		Exception? failure = null;

		foreach (ISshSigner signer in _signers)
		{
			foreach (string algorithm in SshSignatureAlgorithms.Candidates(signer.Algorithms, accepted, context.PublicKeyAlgorithms))
			{
				cancellationToken.ThrowIfCancellationRequested();

				if (!context.AllowsKey(algorithm, signer.PublicKey.Blob))
				{
					continue;
				}

				SshPublicKeyFields request = new() { Algorithm = algorithm, PublicKey = signer.PublicKey.Blob };
				SshAuthenticationReply reply = await SendAsync(context, request, cancellationToken).ConfigureAwait(false);

				if (reply.Status == SshAuthenticationStatus.Failure)
				{
					if (reply.RemainingMethods.Contains(Name))
					{
						continue;
					}

					return;
				}

				RequireAccepted(reply, request);
				byte[] data = SshAuthenticationFields.PublicKeySignedData(
					context.SessionId.Span, context.UserName, context.ServiceName, algorithm, signer.PublicKey.Blob.Span);
				ReadOnlyMemory<byte> signature;

				try
				{
					signature = await signer.SignAsync(algorithm, data, cancellationToken).ConfigureAwait(false);
				}
				catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
				{
					failure = exception;

					continue;
				}

				reply = await SendAsync(context, request with { Signature = signature }, cancellationToken).ConfigureAwait(false);

				switch (reply.Status)
				{
					case SshAuthenticationStatus.Success or SshAuthenticationStatus.PartialSuccess:
						return;
					case SshAuthenticationStatus.Failure when reply.RemainingMethods.Contains(Name):
						break;
					case SshAuthenticationStatus.Failure:
						return;
					default:
						throw Violation("The server answered a signed request with a message of the method.");
				}
			}
		}

		if (failure is not null)
		{
			throw new SshAuthenticationException("A key could not sign, and no other was accepted.", failure);
		}
	}

	private static async ValueTask<SshAuthenticationReply> SendAsync(
		ISshClientAuthenticationContext context,
		SshPublicKeyFields fields,
		CancellationToken cancellationToken)
	{
		await context.SendRequestAsync(SshAuthenticationFields.PublicKey(fields), cancellationToken).ConfigureAwait(false);

		return await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Takes nothing but the answer that names the algorithm and the key of the query.</summary>
	private static void RequireAccepted(SshAuthenticationReply reply, SshPublicKeyFields query)
	{
		if (reply.Status != SshAuthenticationStatus.MethodMessage)
		{
			throw Violation("The server answered a query about a key as a signed request.");
		}

		SshPublicKeyFields accepted = SshAuthenticationMessages.ParsePublicKeyAccepted(reply.Message);

		if (accepted.Algorithm != query.Algorithm || !accepted.PublicKey.Span.SequenceEqual(query.PublicKey.Span))
		{
			throw Violation("The server accepted another key than the one asked about.");
		}
	}

	private static SshException Violation(string message) => new(message) { DisconnectReason = SshDisconnectReason.ProtocolError };
}
