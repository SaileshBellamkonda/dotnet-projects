// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Client.Authentication;

/// <summary>
/// The settings of host key checking and authentication on a client.
/// </summary>
/// <remarks>
/// <para>
/// It is settable, so that configuration can bind it, and a connection copies it when it starts. Instances are not safe
/// for changes from several threads at once.
/// </para>
/// <para>
/// Specification: RFC 4252 sections 5.4 and 8; RFC 4256 section 3.4.
/// </para>
/// </remarks>
public sealed class SshClientAuthenticationOptions
{
	/// <summary>Gets or sets a value that indicates whether a key no verifier trusts is refused, whatever a policy says.</summary>
	/// <value><see langword="false"/> by default. When set, no <see cref="ISshUnknownHostKeyPolicy"/> is asked.</value>
	public bool RefuseUnverifiedHostKeys { get; set; }

	/// <summary>Gets or sets a value that indicates whether banners reach the <see cref="ISshBannerHandler"/>.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool DeliverBanners { get; set; } = true;

	/// <summary>Gets or sets the most banners one connection accepts.</summary>
	/// <value>10 by default. One more ends the connection.</value>
	public int MaximumBanners { get; set; } = 10;

	/// <summary>Gets or sets the longest banner that is accepted.</summary>
	/// <value>In bytes; 8 KiB by default. A longer one ends the connection.</value>
	public int MaximumBannerLength { get; set; } = 8 * 1024;

	/// <summary>Gets or sets the most keyboard-interactive rounds that are answered.</summary>
	/// <value>10 by default.</value>
	public int MaximumPromptRounds { get; set; } = 10;

	/// <summary>Gets or sets the most questions one keyboard-interactive round can hold.</summary>
	/// <value>32 by default. One more ends the connection.</value>
	public int MaximumPrompts { get; set; } = 32;

	/// <summary>Gets or sets the most times a new password is offered.</summary>
	/// <value>3 by default.</value>
	public int MaximumPasswordChangeRounds { get; set; } = 3;

	/// <summary>Gets the only methods the client uses.</summary>
	/// <value>
	/// Method names, such as <c>publickey</c>. Empty by default, which allows every method of the credentials. When it
	/// names methods, the client sends no other one and fails instead of falling back.
	/// </value>
	public IList<string> AllowedMethods { get; } = [];
}
