// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Features;

/// <summary>
/// The feature log of a container as its public contract.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshFeatureCatalog(SshFeatureLog log) : ISshFeatureCatalog
{
	/// <inheritdoc />
	public IReadOnlyList<SshFeatureRecord> Effective => log.Effective();

	/// <inheritdoc />
	public IReadOnlyList<SshFeatureRecord> History => log.History;

	/// <inheritdoc />
	public IReadOnlyList<SshFeatureFinding> Findings => log.Findings;

	/// <inheritdoc />
	public IReadOnlyList<SshFeatureFinding> OpenProblems => log.OpenProblems;

	/// <inheritdoc />
	public SshSeamKind? KindOf(string seam)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);

		return seam switch
		{
			SshFeatureSeams.KEY_EXCHANGE or SshFeatureSeams.PUBLIC_KEY_ALGORITHM or SshFeatureSeams.CIPHER or SshFeatureSeams.MAC
				or SshFeatureSeams.COMPRESSION or SshFeatureSeams.CARRIER_LAYER or SshFeatureSeams.SERVER_MIDDLEWARE
				or SshFeatureSeams.CLIENT_MIDDLEWARE => SshSeamKind.Ordered,
			SshFeatureSeams.LIMITS or SshFeatureSeams.CARRIER_CONNECTOR or SshFeatureSeams.HOST_KEY_VERIFIER or SshFeatureSeams.SIGNER
				or SshFeatureSeams.KNOWN_HOST_STORE or SshFeatureSeams.AUTHORIZED_KEY_STORE or SshFeatureSeams.SECRET_PROVIDER
				or SshFeatureSeams.SESSION_RECORDER or SshFeatureSeams.FORWARDING_NAME_RESOLVER => SshSeamKind.Exclusive,
			SshFeatureSeams.AUDIT_SINK or SshFeatureSeams.FORWARDING_POLICY or SshFeatureSeams.RESTRICTION or SshFeatureSeams.CONNECTION_HOOK
				or SshFeatureSeams.PEER_TEXT_FILTER => SshSeamKind.Multi,
			SshFeatureSeams.KEY_TYPE or SshFeatureSeams.EXTENSION or SshFeatureSeams.AUTHENTICATION_METHOD or SshFeatureSeams.SUBSYSTEM
				or SshFeatureSeams.FORWARDING_PROTOCOL or SshFeatureSeams.FORWARDING_CONNECTOR or SshFeatureSeams.FORWARDING_LISTENER
				or SshFeatureSeams.CHANNEL_HANDLER or SshFeatureSeams.GLOBAL_REQUEST_HANDLER or SshFeatureSeams.CHANNEL_REQUEST_HANDLER => SshSeamKind.Keyed,
			_ => null,
		};
	}

	/// <inheritdoc />
	public bool Has(string seam, string key, string? builderName = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(seam);
		ArgumentException.ThrowIfNullOrWhiteSpace(key);

		return log.Has(seam, key, builderName);
	}
}
