// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.PublicKeys;

/// <summary>
/// The settings of the server side of the public key subsystem.
/// </summary>
/// <remarks>
/// <para>
/// Without an access policy a user adds and removes keys of their own, but not a key with options whose
/// <see cref="SshAuthorizedKey.Owner"/> is not that user, such as a restriction an administrator set, and no
/// certificate or namespace. A key added through the subsystem gets the user as its owner.
/// </para>
/// <para>
/// Specification: RFC 4819 sections 3 to 5; RFC 7076 section 6.
/// </para>
/// </remarks>
public sealed class SshPublicKeySubsystemOptions
{
	/// <summary>Gets or sets where keys are kept.</summary>
	/// <value>
	/// The store, which is normally the one the server authenticates with. <see langword="null"/>, the default, uses
	/// that one.
	/// </value>
	public ISshAuthorizedKeyStore? KeyStore { get; set; }

	/// <summary>Gets or sets where certificates are kept.</summary>
	/// <value><see langword="null"/>, the default, to refuse certificate requests.</value>
	public ISshPublicKeyCertificateStore? CertificateStore { get; set; }

	/// <summary>Gets or sets what users may change.</summary>
	/// <value><see langword="null"/>, the default, for the rules of the remarks.</value>
	public ISshPublicKeyAccessPolicy? AccessPolicy { get; set; }

	/// <summary>Gets or sets the most keys one user may have.</summary>
	/// <value>The default is 100.</value>
	public int MaximumKeysPerUser { get; set; } = 100;

	/// <summary>Gets or sets the longest packet accepted.</summary>
	/// <value>The default is 262144. A longer one closes the channel.</value>
	public int MaximumPacketLength { get; set; } = 262144;

	/// <summary>Gets the attributes the server implements.</summary>
	/// <value>
	/// A critical attribute that is not listed fails the request. The default names the ones the server applies.
	/// </value>
	public IList<SshPublicKeyAttributeSupport> Attributes { get; } =
	[
		new("comment", false),
		new("comment-language", false),
		new("command-override", false),
		new("subsystem", false),
		new("from", false),
		new("port-forward", false),
		new("reverse-forward", false),
	];

	/// <summary>Gets the certificate formats the server reads.</summary>
	/// <value>Empty by default: every certificate is <see cref="SshPublicKeyStatus.CertificateNotSupported"/>.</value>
	public IList<string> CertificateFormats { get; } = [];
}
