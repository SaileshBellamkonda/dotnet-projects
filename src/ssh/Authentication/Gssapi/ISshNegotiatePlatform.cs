// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// Where <see cref="SshKerberosMechanism"/> gets its contexts: the negotiate API of .NET, or what a test puts in its
/// place.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="NegotiateAuthentication"/> is sealed, so the options it would be made from are the seam.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshNegotiatePlatform
{
	/// <summary>Makes the context of a client.</summary>
	/// <param name="options">The options of the platform context.</param>
	/// <returns>A new context, which the caller disposes.</returns>
	ISshGssContext CreateClient(NegotiateAuthenticationClientOptions options);

	/// <summary>Makes the context of a server.</summary>
	/// <param name="options">The options of the platform context.</param>
	/// <returns>A new context, which the caller disposes.</returns>
	ISshGssContext CreateServer(NegotiateAuthenticationServerOptions options);
}
