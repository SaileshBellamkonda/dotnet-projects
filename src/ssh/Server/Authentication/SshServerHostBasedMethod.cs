// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Authentication;

namespace GoldBull.Ssh.Server.Authentication;

/// <summary>The <c>hostbased</c> method: the key of the client's host vouches for a user of that host.</summary>
/// <remarks>
/// <para>
/// The signature is checked here; the verifier, which is asked only about a request that proves the key, says whether
/// the key is the named host's and whether that host's user may log in as this one. A server has the method only where a
/// verifier is configured.
/// </para>
/// <para>
/// Specification: RFC 4252 section 9.
/// </para>
/// </remarks>
internal sealed class SshServerHostBasedMethod(ISshRegistry registry, ISshHostBasedVerifier verifier) : ISshServerAuthenticationMethod
{
	/// <inheritdoc />
	public string Name => "hostbased";

	/// <inheritdoc />
	// Nothing secret is sent, but a login over a transport that does not detect a change hands the session to whoever is
	// on the way.
	public SshTransportProtections RequiredProtection => SshTransportProtections.Integrity;

	/// <inheritdoc />
	public IReadOnlyList<SshMessageDeclaration> Messages => [];

	/// <inheritdoc />
	public async ValueTask<SshServerAuthenticationResult> AuthenticateAsync(
		ISshServerAuthenticationContext context,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(context);
		SshHostBasedFields fields = SshAuthenticationFields.ParseHostBased(context.RequestFields.Span);

		if (!registry.PublicKeyAlgorithms.TryGet(fields.Algorithm, out ISshPublicKeyAlgorithm? algorithm)
			|| !registry.KeyTypes.TryGet(algorithm.KeyType, out ISshKeyType? type)
			|| !type.IsValidPublicKey(fields.HostKey.Span))
		{
			return new SshServerAuthenticationResult();
		}

		SshPublicKey key = new() { KeyType = type.Name, Blob = fields.HostKey };

		// Who the client says it is goes to the audit, whether it passes or not.
		string fingerprint = SshFingerprint.Sha256(type.GetFingerprintInput(key).Span);
		Dictionary<string, string> claimed = new(StringComparer.Ordinal)
		{
			["client-host"] = fields.ClientHostName,
			["client-user"] = fields.ClientUserName,
		};
		SshServerAuthenticationResult rejected = new() { KeyFingerprint = fingerprint, AuditProperties = claimed };
		byte[] signed = SshAuthenticationFields.HostBasedSignedData(context.SessionId.Span, context.UserName, context.ServiceName, fields);

		if (!algorithm.Verify(key, signed, fields.Signature.Span))
		{
			return rejected;
		}

		SshHostBasedAttempt attempt = new()
		{
			UserName = context.UserName,
			ClientHostName = fields.ClientHostName,
			ClientUserName = fields.ClientUserName,
			HostKey = key,
			Algorithm = fields.Algorithm,
			RemoteEndPoint = context.RemoteEndPoint,
		};

		return !await verifier.VerifyAsync(attempt, cancellationToken).ConfigureAwait(false)
			? rejected
			: new SshServerAuthenticationResult
			{
				Decision = SshServerAuthenticationDecision.Accepted,
				KeyFingerprint = fingerprint,
				AuditProperties = claimed,
			};
	}
}
