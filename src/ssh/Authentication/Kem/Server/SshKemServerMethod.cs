// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;
using GoldBull.Ssh.Server.Authentication;

namespace GoldBull.Ssh.Authentication.Kem.Server;

// The server half of publickey-kem. A key is checked for its form and authorized before anything is encapsulated for it,
// and authorized again once the client has shown that it holds the private key. One challenge is pending at a time: it
// lives in the call that sent it, and ends with it.
// Specification: draft-liu-sshm-kem-userauth-00 sections 4.1 to 4.3, 5.3 and 7.2; FIPS 203 section 7.2.
internal sealed class SshKemServerMethod(ISshKemProvider provider, SshKemAuthenticationOptions options, TimeProvider time)
	: ISshServerAuthenticationMethod
{
	// The modulus of ML-KEM, and the length of the seed that ends an encapsulation key.
	private const int MODULUS = 3329;

	private const int SEED_LENGTH = 32;

	// The session identifier is one array for as long as a connection lives, so it stands for the connection.
	private readonly ConditionalWeakTable<byte[], StrongBox<int>> _encapsulations = [];

	private readonly int _maximum = options.MaximumAttempts;

	private readonly TimeSpan _timeout = options.ChallengeTimeout;

	public string Name => SshKemAlgorithmNames.METHOD;

	public SshTransportProtections RequiredProtection => SshTransportProtections.Integrity;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } =
	[
		new(SshKemMessages.CHALLENGE, SentByServer: true, MaximumCount: 1),
		new(SshKemMessages.RESPONSE, SentByServer: false, MaximumCount: 1),
	];

	public bool IsAvailable(IDisposable? keyExchangeState) => provider.IsSupported;

	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
		ISshServerAuthenticationContext context,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		(string algorithm, ReadOnlyMemory<byte> blob) = SshKemMessages.ReadRequestFields(context.RequestFields.Span);

		if (!provider.IsSupported || SshKemParameterSet.Find(algorithm) is not { } set || !TryReadKey(blob.Span, set, out byte[]? key))
		{
			return new SshServerAuthenticationResult();
		}

		SshPublicKey publicKey = new() { KeyType = set.KeyFormat, Blob = blob };
		string fingerprint = SshFingerprint.Sha256(blob.Span);
		SshPublicKeyVerification allowed = await VerifyAsync(context, publicKey, algorithm, isQuery: true, cancellationToken)
			.ConfigureAwait(false);

		if (!allowed.Accepted)
		{
			return Rejected(fingerprint, allowed);
		}

		Spend(context.SessionId);

		byte[] ciphertext = new byte[set.Set.CiphertextSizeInBytes];
		byte[] secret = new byte[SshKemMessages.SECRET_LENGTH];
		SshMessage challenge;
		byte[] expected;

		try
		{
			await provider.EncapsulateAsync(algorithm, key, ciphertext, secret, cancellationToken).ConfigureAwait(false);

			// A secret that was never written is one that anybody knows.
			if (!secret.AsSpan().ContainsAnyExcept((byte)0))
			{
				return Rejected(fingerprint, allowed);
			}

			challenge = SshKemMessages.WriteChallenge(algorithm, blob.Span, ciphertext);
			expected = SshKemMessages.Confirm(
				secret, context.SessionId.Span, context.UserName, context.ServiceName, context.RequestFields, challenge.Body.Span);
		}
		finally
		{
			CryptographicOperations.ZeroMemory(secret);
		}

		try
		{
			if (!await IsConfirmedAsync(context, challenge, expected, cancellationToken).ConfigureAwait(false))
			{
				return Rejected(fingerprint, allowed);
			}
		}
		finally
		{
			CryptographicOperations.ZeroMemory(expected);
		}

		// The key can have been taken away while the client worked on the challenge.
		SshPublicKeyVerification verification = await VerifyAsync(context, publicKey, algorithm, isQuery: false, cancellationToken)
			.ConfigureAwait(false);

		return !verification.Accepted
			? Rejected(fingerprint, verification)
			: new SshServerAuthenticationResult
			{
				Decision = SshServerAuthenticationDecision.Accepted,
				KeyFingerprint = fingerprint,
				PublicKey = publicKey,
				KeyOptions = verification.Options,
				AuditProperties = verification.AuditProperties,
			};
	}

	private static ValueTask<SshPublicKeyVerification> VerifyAsync(
		ISshServerAuthenticationContext context,
		SshPublicKey publicKey,
		string algorithm,
		bool isQuery,
		CancellationToken cancellationToken) =>
		context.VerifyPublicKeyAsync(
			new SshPublicKeyAttempt
			{
				UserName = context.UserName,
				PublicKey = publicKey,
				Algorithm = algorithm,
				RemoteEndPoint = context.RemoteEndPoint,
				IsQuery = isQuery,
			},
			cancellationToken);

	private static SshServerAuthenticationResult Rejected(string fingerprint, SshPublicKeyVerification verification) =>
		new() { KeyFingerprint = fingerprint, AuditProperties = verification.AuditProperties };

	// The key bytes of a blob that names the format of the algorithm, has the length of its parameter set and passes the
	// modulus check, which is made here so that it does not depend on what a platform checks on import.
	private static bool TryReadKey(ReadOnlySpan<byte> blob, SshKemParameterSet set, [NotNullWhen(true)] out byte[]? key)
	{
		key = null;

		try
		{
			SshDataReader reader = new(blob);

			if (reader.ReadText() != set.KeyFormat)
			{
				return false;
			}

			ReadOnlySpan<byte> bytes = reader.ReadString();

			if (reader.Remaining != 0 || bytes.Length != set.Set.EncapsulationKeySizeInBytes || !IsReduced(bytes[..^SEED_LENGTH]))
			{
				return false;
			}

			key = bytes.ToArray();

			return true;
		}
		catch (SshException)
		{
			return false;
		}
	}

	// Two coefficients of 12 bits in every three bytes, each below the modulus.
	private static bool IsReduced(ReadOnlySpan<byte> coefficients)
	{
		for (int offset = 0; offset < coefficients.Length; offset += 3)
		{
			int first = coefficients[offset] | ((coefficients[offset + 1] & 0x0F) << 8);
			int second = (coefficients[offset + 1] >> 4) | (coefficients[offset + 2] << 4);

			if (first >= MODULUS || second >= MODULUS)
			{
				return false;
			}
		}

		return true;
	}

	private void Spend(ReadOnlyMemory<byte> sessionId)
	{
		if (sessionId.IsEmpty || !MemoryMarshal.TryGetArray(sessionId, out ArraySegment<byte> segment) || segment.Array is not byte[] connection)
		{
			throw new SshException("There is no session identifier to count the encapsulations of the connection by.");
		}

		StrongBox<int> spent = _encapsulations.GetValue(connection, static _ => new StrongBox<int>());

		if (Interlocked.Increment(ref spent.Value) > _maximum)
		{
			throw new SshDisconnectedException("The client asked for too many challenges.")
			{
				DisconnectReason = SshDisconnectReason.NoMoreAuthMethodsAvailable,
			};
		}
	}

	// Sends the challenge and judges the one response to it, which has to come in time.
	private async ValueTask<bool> IsConfirmedAsync(
		ISshServerAuthenticationContext context,
		SshMessage challenge,
		byte[] expected,
		CancellationToken cancellationToken)
	{
		// The time runs from before the challenge leaves.
		using CancellationTokenSource late = new(_timeout, time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(late.Token, cancellationToken);
		await context.SendAsync(challenge, cancellationToken).ConfigureAwait(false);
		SshMessage response;

		try
		{
			response = await context.ReceiveAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (late.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return false;
		}

		return CryptographicOperations.FixedTimeEquals(expected, SshKemMessages.ReadResponse(response.Body.Span))
			&& !late.IsCancellationRequested;
	}
}
