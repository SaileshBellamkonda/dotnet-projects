// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// Adds GSS-API to a client or a server. The authentication methods are added with the method verbs of each side.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 8732 sections 4 and 5.2.
/// </para>
/// </remarks>
public static class SshGssapiBuilderExtensions
{
	/// <summary>Adds the three GSS key exchange methods of a mechanism, on nistp256, nistp384 and nistp521.</summary>
	/// <param name="scope">The algorithm scope.</param>
	/// <param name="owner">The assembly or package that registers them.</param>
	/// <param name="mechanism">The mechanism of the contexts.</param>
	/// <param name="configure">Changes the settings of the three methods.</param>
	/// <returns><paramref name="scope"/>.</returns>
	public static ISshAlgorithmsBuilder AddGssKeyExchange(
		this ISshAlgorithmsBuilder scope,
		string owner,
		ISshGssMechanism mechanism,
		Action<SshGssKeyExchangeOptions>? configure = null) => throw new NotImplementedException();
}
