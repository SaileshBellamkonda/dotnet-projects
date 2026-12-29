// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The settings of the <c>gssapi-with-mic</c> method of a server.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 4462 sections 3.4 to 3.6.
/// </para>
/// </remarks>
public sealed class SshGssapiServerOptions
{
	/// <summary>Gets or sets a value that indicates whether a context without integrity is refused.</summary>
	/// <value><see langword="true"/> by default.</value>
	public bool RequireIntegrity { get; set; } = true;

	/// <summary>Gets or sets the most tokens a client may send in one exchange.</summary>
	/// <value>10 by default.</value>
	public int MaximumTokenRounds { get; set; } = 10;
}
