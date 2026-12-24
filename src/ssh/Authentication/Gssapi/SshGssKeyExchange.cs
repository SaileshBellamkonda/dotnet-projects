// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// GSS-API key exchange with ECDH on a NIST curve: <c>gss-nistp256-sha256-</c>, <c>gss-nistp384-sha384-</c> or
/// <c>gss-nistp521-sha512-</c>, followed by the suffix of the mechanism.
/// </summary>
/// <remarks>
/// <para>
/// The server is proved by a GSS integrity code over the exchange hash, so a method needs no host key; a server that
/// has one sends it. A client requests mutual authentication and integrity and fails the exchange without either. Every
/// failure is an <see cref="SshException"/> with <see cref="SshDisconnectReason.KeyExchangeFailed"/>, and a status text
/// of the peer is escaped in its message.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 2.1, 2.3 and 5; RFC 8732 sections 4, 5.1 and 5.2.
/// </para>
/// </remarks>
public sealed class SshGssKeyExchange : ISshKeyExchangeAlgorithm
{
	private const byte INIT = 30;
	private const byte CONTINUE = 31;
	private const byte COMPLETE = 32;
	private const byte HOST_KEY = 33;
	// Gap AUT-G20.
	private const byte ERROR = 34;
	private const int MAXIMUM_STATUS_LENGTH = 256;

	private readonly ISshGssMechanism _mechanism;
	private readonly ECCurve _curve;
	private readonly bool _delegateCredentials;
	private readonly NetworkCredential? _credential;
	private readonly int _maximumTokenRounds;

	private SshGssKeyExchange(
		string prefix,
		ECCurve curve,
		ISshHash hash,
		int securityStrength,
		ISshGssMechanism mechanism,
		SshGssKeyExchangeOptions? options)
	{
		ArgumentNullException.ThrowIfNull(mechanism);

		if (SshGssMessages.IsSpnego(mechanism.Oid.Span))
		{
			throw new ArgumentException("SPNEGO is not used as the mechanism of a key exchange.", nameof(mechanism));
		}

		options ??= new SshGssKeyExchangeOptions();
		ArgumentOutOfRangeException.ThrowIfLessThan(options.MaximumTokenRounds, 1, nameof(options));
		_mechanism = mechanism;
		_curve = curve;
		_delegateCredentials = options.DelegateCredentials;
		_credential = options.Credential;
		_maximumTokenRounds = options.MaximumTokenRounds;
		Name = GetMethodName(prefix, mechanism.Oid.Span);
		Hash = hash;
		SecurityStrength = securityStrength;
		Messages =
		[
			new(INIT, SentByServer: false, MaximumCount: 1),
			new(CONTINUE, SentByServer: false, _maximumTokenRounds),
			// One more than the limit, for an error token after it.
			new(CONTINUE, SentByServer: true, _maximumTokenRounds + 1),
			new(COMPLETE, SentByServer: true, MaximumCount: 1),
			new(HOST_KEY, SentByServer: true, MaximumCount: 1),
			new(ERROR, SentByServer: true, MaximumCount: 1),
		];
	}

	/// <inheritdoc/>
	public string Name { get; }

	/// <inheritdoc/>
	public ISshHash Hash { get; }

	/// <inheritdoc/>
	// Gap AUT-G12.
	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.Mpint;

	/// <inheritdoc/>
	public SshServerProof ServerProof => SshServerProof.Method;

	/// <inheritdoc/>
	/// <remarks>The method needs no host key, so it also runs with the <c>null</c> host key algorithm.</remarks>
	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.None;

	/// <inheritdoc/>
	public int SecurityStrength { get; }

	/// <inheritdoc/>
	public IReadOnlyList<SshMessageDeclaration> Messages { get; }

	/// <summary>Makes the method on nistp256 with SHA-256.</summary>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <returns>The method.</returns>
	/// <exception cref="ArgumentException">Thrown when the mechanism is <see langword="null"/> or SPNEGO.</exception>
	public static SshGssKeyExchange NistP256(ISshGssMechanism mechanism, SshGssKeyExchangeOptions? options = null) =>
		new("gss-nistp256-sha256-", ECCurve.NamedCurves.nistP256, SshSha2Hash.Sha256, 128, mechanism, options);

	/// <summary>Makes the method on nistp384 with SHA-384.</summary>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <returns>The method.</returns>
	/// <exception cref="ArgumentException">Thrown when the mechanism is <see langword="null"/> or SPNEGO.</exception>
	public static SshGssKeyExchange NistP384(ISshGssMechanism mechanism, SshGssKeyExchangeOptions? options = null) =>
		new("gss-nistp384-sha384-", ECCurve.NamedCurves.nistP384, SshSha2Hash.Sha384, 192, mechanism, options);

	/// <summary>Makes the method on nistp521 with SHA-512.</summary>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="options">The settings; <see langword="null"/> uses the defaults.</param>
	/// <returns>The method.</returns>
	/// <exception cref="ArgumentException">Thrown when the mechanism is <see langword="null"/> or SPNEGO.</exception>
	public static SshGssKeyExchange NistP521(ISshGssMechanism mechanism, SshGssKeyExchangeOptions? options = null) =>
		// Gap AUT-G13.
		new("gss-nistp521-sha512-", ECCurve.NamedCurves.nistP521, SshSha2Hash.Sha512, 256, mechanism, options);

	/// <summary>Forms the name of a GSS method: the prefix and the base64 of the MD5 of the mechanism identifier.</summary>
	/// <param name="prefix">The prefix, which ends in <c>-</c>.</param>
	/// <param name="mechanismOid">The DER encoded object identifier of the mechanism.</param>
	/// <returns>The name. MD5 only forms a name here; nothing is protected by it.</returns>
	/// <exception cref="ArgumentException">Thrown when an argument is empty.</exception>
	[SuppressMessage("Security", "CA5351:Do Not Use Broken Cryptographic Algorithms", Justification = "MD5 only forms the method name (RFC 4462 section 2.3).")]
	public static string GetMethodName(string prefix, ReadOnlySpan<byte> mechanismOid)
	{
		ArgumentException.ThrowIfNullOrEmpty(prefix);

		return mechanismOid.IsEmpty
			? throw new ArgumentException("The mechanism has no identifier.", nameof(mechanismOid))
			: prefix + Convert.ToBase64String(MD5.HashData(mechanismOid));
	}

	/// <inheritdoc/>
	public async ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);

		// RFC 4462 section 7.1: an address names no service, and no name is looked up for it.
		if (IPAddress.TryParse(context.HostName, out _))
		{
			throw Failed("GSS key exchange needs the name of the server, not its address.");
		}

		ISshGssContext? gss = _mechanism.CreateClientContext(new SshGssClientContextOptions
		{
			TargetName = "host@" + context.HostName,
			DelegateCredentials = _delegateCredentials,
			RequireMutualAuthentication = true,
			Credential = _credential,
		});

		try
		{
			using SshEcdhKeyPair pair = new(_curve);
			SshGssStep step = gss.ProcessToken([]);

			if (step.Error is SshGssError error)
			{
				throw Failed(error.Message);
			}

			ThrowUnlessProtected(gss);

			if (step.OutputToken.IsEmpty)
			{
				throw Failed("The GSS context made no token.");
			}

			await context.SendAsync(new SshMessage(INIT, Init(step.OutputToken.Span, pair.PublicPoint.Span)), cancellationToken).ConfigureAwait(false);
			SshKeyExchangeResult result = await AnswerServerAsync(context, gss, pair, cancellationToken).ConfigureAwait(false);

			// The state owns the context from here on.
			gss = null;

			return result;
		}
		finally
		{
			gss?.Dispose();
		}
	}

	/// <inheritdoc/>
	public async ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		SshMessage init = await ExpectAsync(context, INIT, cancellationToken).ConfigureAwait(false);
		(byte[] token, byte[] clientPoint) = ReadInit(init.Body);
		using SshEcdhKeyPair pair = new(_curve);

		// The point of the client is checked before anything is done with its token.
		byte[] secret = pair.ComputeSharedSecret(clientPoint);
		ISshGssContext? gss = null;

		try
		{
			gss = _mechanism.CreateServerContext();

			if (!context.HostKeyBlob.IsEmpty)
			{
				await context.SendAsync(new SshMessage(HOST_KEY, SshGssMessages.Field(context.HostKeyBlob.Span)), cancellationToken)
					.ConfigureAwait(false);
			}

			ReadOnlyMemory<byte> last = await AcceptContextAsync(context, gss, token, cancellationToken).ConfigureAwait(false);
			byte[] hash = ExchangeHash(context, context.HostKeyBlob.Span, clientPoint, pair.PublicPoint.Span, secret);
			byte[] code = gss.ComputeIntegrityCode(hash);
			await context.SendAsync(new SshMessage(COMPLETE, Complete(pair.PublicPoint.Span, code, last.Span)), cancellationToken)
				.ConfigureAwait(false);
			SshKeyExchangeResult result = new() { SharedSecret = secret, ExchangeHash = hash, KeyExchangeState = new SshGssKeyExchangeState(gss) };
			gss = null;
			secret = [];

			return result;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(secret);
			gss?.Dispose();
		}
	}

	private static SshException Failed(string message, string? peerStatus = null) =>
		new(peerStatus is null ? message : $"{message} The server reported: {peerStatus}")
		{
			DisconnectReason = SshDisconnectReason.KeyExchangeFailed,
		};

	// RFC 4462 section 2.1 and RFC 8732 section 5.1: an established context without both fails the exchange.
	private static void ThrowUnlessProtected(ISshGssContext gss)
	{
		if (gss.IsCompleted && !(gss.HasMutualAuthentication && gss.HasIntegrity))
		{
			throw Failed("The GSS context lacks mutual authentication or integrity.");
		}
	}

	private static async ValueTask<SshMessage> ExpectAsync(ISshKeyExchangeContext context, byte number, CancellationToken cancellationToken)
	{
		SshMessage message = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

		return message.Number == number ? message : throw Failed($"Message {message.Number} is out of order.");
	}

	private static byte[] Init(ReadOnlySpan<byte> token, ReadOnlySpan<byte> publicPoint)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(token);
		writer.WriteString(publicPoint);

		return output.WrittenSpan.ToArray();
	}

	private static (byte[] Token, byte[] ClientPoint) ReadInit(ReadOnlyMemory<byte> body)
	{
		SshDataReader reader = new(body.Span);
		byte[] token = reader.ReadString().ToArray();
		byte[] point = reader.ReadString().ToArray();

		return reader.Remaining == 0 ? (token, point) : throw Failed("A message has bytes after its fields.");
	}

	private static byte[] Complete(ReadOnlySpan<byte> publicPoint, ReadOnlySpan<byte> integrityCode, ReadOnlySpan<byte> token)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(publicPoint);
		writer.WriteString(integrityCode);
		writer.WriteBoolean(!token.IsEmpty);

		if (!token.IsEmpty)
		{
			writer.WriteString(token);
		}

		return output.WrittenSpan.ToArray();
	}

	private static (byte[] ServerPoint, byte[] IntegrityCode, byte[] Token) ReadComplete(ReadOnlyMemory<byte> body)
	{
		SshDataReader reader = new(body.Span);
		byte[] point = reader.ReadString().ToArray();
		byte[] code = reader.ReadString().ToArray();
		byte[] token = reader.ReadBoolean() ? reader.ReadString().ToArray() : [];

		return reader.Remaining == 0 ? (point, code, token) : throw Failed("A message has bytes after its fields.");
	}

	/// <summary>Reads the status text of an error message, escaped and cut.</summary>
	private static string ReadStatus(ReadOnlyMemory<byte> body)
	{
		SshDataReader reader = new(body.Span);
		reader.ReadUInt32();
		reader.ReadUInt32();
		string text = Encoding.UTF8.GetString(reader.ReadString());

		return SshPeerText.ForLog(text.Length > MAXIMUM_STATUS_LENGTH ? text[..MAXIMUM_STATUS_LENGTH] : text);
	}

	private byte[] ExchangeHash(
		ISshKeyExchangeContext context,
		ReadOnlySpan<byte> hostKey,
		ReadOnlySpan<byte> clientPoint,
		ReadOnlySpan<byte> serverPoint,
		ReadOnlySpan<byte> secret)
	{
		ArrayBufferWriter<byte> output = new();
		SshDataWriter writer = new(output);
		writer.WriteString(hostKey);
		writer.WriteString(clientPoint);
		writer.WriteString(serverPoint);
		byte[] hash = new byte[Hash.HashLength];
		context.ComputeExchangeHash(output.WrittenSpan, secret, hash);

		return hash;
	}

	/// <summary>Takes the client's tokens until the context is established.</summary>
	/// <returns>The server's last token, which goes with the completion; empty when there is none.</returns>
	private async ValueTask<ReadOnlyMemory<byte>> AcceptContextAsync(
		ISshServerKeyExchangeContext context,
		ISshGssContext gss,
		byte[] token,
		CancellationToken cancellationToken)
	{
		SshGssStep step = gss.ProcessToken(token);
		int tokens = 1;

		while (true)
		{
			if (step.Error is SshGssError error)
			{
				await context.SendAsync(new SshMessage(ERROR, SshGssMessages.Error(error)), cancellationToken).ConfigureAwait(false);

				if (!step.OutputToken.IsEmpty)
				{
					await context.SendAsync(new SshMessage(CONTINUE, SshGssMessages.Field(step.OutputToken.Span)), cancellationToken)
						.ConfigureAwait(false);
				}

				throw Failed(error.Message);
			}

			ThrowUnlessProtected(gss);

			if (gss.IsCompleted)
			{
				return step.OutputToken;
			}

			if (step.OutputToken.IsEmpty)
			{
				throw Failed("The GSS context needs a token and made none.");
			}

			await context.SendAsync(new SshMessage(CONTINUE, SshGssMessages.Field(step.OutputToken.Span)), cancellationToken).ConfigureAwait(false);
			SshMessage next = await ExpectAsync(context, CONTINUE, cancellationToken).ConfigureAwait(false);

			// Gap AUT-G19.
			if (++tokens > _maximumTokenRounds)
			{
				throw Failed("The GSS context takes more tokens than the server accepts.");
			}

			step = gss.ProcessToken(SshGssMessages.ReadField(next.Body));
		}
	}

	/// <summary>Goes on with the context as the server answers, and checks its completion.</summary>
	private async ValueTask<SshKeyExchangeResult> AnswerServerAsync(
		ISshClientKeyExchangeContext context,
		ISshGssContext gss,
		SshEcdhKeyPair pair,
		CancellationToken cancellationToken)
	{
		byte[] hostKey = [];
		string? status = null;
		int tokens = 1;

		for (bool first = true; ; first = false)
		{
			SshMessage message = await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);

			switch (message.Number)
			{
				case HOST_KEY when first:
					hostKey = SshGssMessages.ReadField(message.Body);

					break;
				case ERROR:
					status = ReadStatus(message.Body);

					break;
				case CONTINUE when !gss.IsCompleted:
					SshGssStep step = gss.ProcessToken(SshGssMessages.ReadField(message.Body));

					if (step.Error is SshGssError error)
					{
						if (!step.OutputToken.IsEmpty)
						{
							await context.SendAsync(new SshMessage(CONTINUE, SshGssMessages.Field(step.OutputToken.Span)), cancellationToken)
								.ConfigureAwait(false);
						}

						throw Failed(error.Message, status);
					}

					ThrowUnlessProtected(gss);

					if (!step.OutputToken.IsEmpty)
					{
						if (++tokens > _maximumTokenRounds)
						{
							throw Failed("The GSS context takes more tokens than this client sends.");
						}

						await context.SendAsync(new SshMessage(CONTINUE, SshGssMessages.Field(step.OutputToken.Span)), cancellationToken)
							.ConfigureAwait(false);
					}
					else if (!gss.IsCompleted)
					{
						throw Failed("The GSS context needs a token and made none.", status);
					}

					break;
				case COMPLETE:
					return Finish(context, gss, pair, hostKey, message.Body, status);
				default:
					throw Failed($"Message {message.Number} is out of order.", status);
			}
		}
	}

	private SshKeyExchangeResult Finish(
		ISshClientKeyExchangeContext context,
		ISshGssContext gss,
		SshEcdhKeyPair pair,
		byte[] hostKey,
		ReadOnlyMemory<byte> body,
		string? status)
	{
		(byte[] serverPoint, byte[] code, byte[] token) = ReadComplete(body);

		if (token.Length > 0)
		{
			if (gss.IsCompleted)
			{
				throw Failed("The server sent a token for a context that is established already.", status);
			}

			SshGssStep step = gss.ProcessToken(token);

			if (step.Error is SshGssError error)
			{
				throw Failed(error.Message, status);
			}

			if (!step.OutputToken.IsEmpty)
			{
				throw Failed("The GSS context wants to answer the server's last token.", status);
			}
		}

		if (!gss.IsCompleted)
		{
			throw Failed("The server completed the exchange before the context was established.", status);
		}

		ThrowUnlessProtected(gss);
		byte[] secret = pair.ComputeSharedSecret(serverPoint);
		bool handed = false;

		try
		{
			byte[] hash = ExchangeHash(context, hostKey, pair.PublicPoint.Span, serverPoint, secret);

			if (!gss.VerifyIntegrityCode(hash, code))
			{
				throw Failed("The integrity code of the server is not valid.", status);
			}

			SshKeyExchangeResult result = new()
			{
				SharedSecret = secret,
				ExchangeHash = hash,
				HostKeyBlob = hostKey,
				KeyExchangeState = new SshGssKeyExchangeState(gss),
			};
			handed = true;

			return result;
		}
		finally
		{
			if (!handed)
			{
				CryptographicOperations.ZeroMemory(secret);
			}
		}
	}

	/// <inheritdoc />
	public override bool Equals(object? obj) => obj is SshGssKeyExchange other && other.Name == Name
		&& other._mechanism.Equals(_mechanism)
		&& ReferenceEquals(other._credential, _credential)
		&& other._delegateCredentials == _delegateCredentials
		&& other._maximumTokenRounds == _maximumTokenRounds;

	/// <inheritdoc />
	public override int GetHashCode() => Name.GetHashCode(StringComparison.Ordinal);
}
