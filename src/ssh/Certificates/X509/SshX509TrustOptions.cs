// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Ssh.Certificates.X509;

/// <summary>
/// What the two verifiers of this package share: the trusted roots and the checks. Unset checks are the strict ones of
/// this package.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 6187 sections 2.1 and 5.
/// </para>
/// </remarks>
public abstract class SshX509TrustOptions
{
	/// <summary>Initializes a new instance of the <see cref="SshX509TrustOptions"/> class.</summary>
	private protected SshX509TrustOptions()
	{
	}

	/// <summary>Gets the trusted roots of <see cref="SshX509ChainValidator"/>.</summary>
	/// <value>Empty by default, which refuses every chain. Not used with a <see cref="ChainValidator"/> of your own.</value>
	public X509Certificate2Collection TrustedRoots { get; } = [];

	/// <summary>Gets or sets the chain validator.</summary>
	/// <value><see langword="null"/>, the default, for <see cref="SshX509ChainValidator"/> with <see cref="TrustedRoots"/>.</value>
	public ISshX509ChainValidator? ChainValidator { get; set; }

	/// <summary>Gets or sets the revocation checker.</summary>
	/// <value><see langword="null"/>, the default, for <see cref="SshX509OcspRevocationChecker"/>.</value>
	public ISshX509RevocationChecker? RevocationChecker { get; set; }

	/// <summary>Gets or sets what sends the requests of the default revocation checker.</summary>
	/// <value><see langword="null"/>, the default, for <see cref="SshX509HttpOcspClient"/>.</value>
	public ISshX509OcspClient? OcspClient { get; set; }

	/// <summary>Gets or sets how long one request of the default revocation checker may take.</summary>
	/// <value>The default is 10 seconds (GoldBull design).</value>
	public TimeSpan OcspTimeout { get; set; } = TimeSpan.FromSeconds(10);

	/// <summary>
	/// Gets or sets whether the default revocation checker accepts a certificate that names no OCSP responder and has no
	/// stapled response.
	/// </summary>
	/// <value>
	/// <see langword="false"/> by default, so that such a certificate is refused. It goes for every certificate of a path
	/// below the root. It has no effect when <see cref="RevocationChecker"/> is set.
	/// </value>
	public bool AcceptsCertificatesWithoutResponder { get; set; }

	/// <summary>Gets or sets the clock of the default checks.</summary>
	/// <value>The default is <see cref="TimeProvider.System"/>.</value>
	public TimeProvider TimeProvider { get; set; } = TimeProvider.System;

	/// <summary>Gets the limits on what a peer sends.</summary>
	/// <value>The limits, with their defaults.</value>
	public SshX509Limits Limits { get; } = new();
}
