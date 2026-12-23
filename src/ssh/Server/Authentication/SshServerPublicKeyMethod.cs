// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Authentication;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>publickey</c> method: the client proves that it holds the private half of a key the user may use.</summary>
/// <remarks>
/// <para>
/// The verifier says whether the key may be used; the signature is checked here, and only for such a key. A key of an
/// algorithm that is not registered, or that is not a sound key of that algorithm, never reaches the verifier.
/// </para>
/// <para>
/// Specification: RFC 4252 section 7; RFC 8332 section 3.
/// </para>
/// </remarks>
internal sealed class SshServerPublicKeyMethod(ISshRegistry registry, ISshPublicKeyVerifier verifier) : ISshServerAuthenticationMethod
{
	private const byte PUBLIC_KEY_ACCEPTED = 60;

	/// <inheritdoc />
	public string Name => "publickey";

	/// <inheritdoc />
	// Nothing secret is sent, but a login over a transport that does not detect a change hands the session to whoever is
	// on the way.
	public SshTransportProtections RequiredProtection => SshTransportProtections.Integrity;

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new SshMessageDeclaration(PUBLIC_KEY_ACCEPTED, SentByServer: true, MaximumCount: 1)];

	/// <inheritdoc />
	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
		ISshServerAuthenticationContext context,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		SshPublicKeyFields fields = SshAuthenticationFields.ParsePublicKey(context.RequestFields.Span);

		if (!registry.PublicKeyAlgorithms.TryGet(fields.Algorithm, out ISshPublicKeyAlgorithm? algorithm)
			|| !registry.KeyTypes.TryGet(algorithm.KeyType, out ISshKeyType? type)
			|| !type.IsValidPublicKey(fields.PublicKey.Span))
		{
			return new SshServerAuthenticationResult();
		}

		SshPublicKey key = new() { KeyType = type.Name, Blob = fields.PublicKey };
		string fingerprint = SshFingerprint.Sha256(type.GetFingerprintInput(key).Span);
		SshPublicKeyAttempt attempt = new()
		{
			UserName = context.UserName,
			PublicKey = key,
			Algorithm = fields.Algorithm,
			RemoteEndPoint = context.RemoteEndPoint,
			IsQuery = fields.Signature is null,
		};
		SshPublicKeyVerification verification = await verifier.VerifyAsync(attempt, cancellationToken).ConfigureAwait(false);

		SshServerAuthenticationResult rejected = new() { KeyFingerprint = fingerprint, AuditProperties = verification.AuditProperties };

		if (!verification.Accepted)
		{
			return rejected;
		}

		if (fields.Signature is not ReadOnlyMemory<byte> signature)
		{
			await context.SendAsync(SshAuthenticationMessages.PublicKeyAccepted(fields.Algorithm, fields.PublicKey), cancellationToken)
				.ConfigureAwait(false);

			return new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Answered };
		}

		byte[] signed = SshAuthenticationFields.PublicKeySignedData(
			context.SessionId.Span, context.UserName, context.ServiceName, fields.Algorithm, fields.PublicKey.Span);

		return !algorithm.Verify(key, signed, signature.Span)
			? rejected
			: new SshServerAuthenticationResult
			{
				Decision = SshServerAuthenticationDecision.Accepted,
				KeyFingerprint = fingerprint,
				// Copied, since the request it lies in does not outlive the attempt.
				PublicKey = new SshPublicKey { KeyType = type.Name, Blob = fields.PublicKey.ToArray() },
				KeyOptions = verification.Options,
				AuditProperties = verification.AuditProperties,
			};
	}
}
