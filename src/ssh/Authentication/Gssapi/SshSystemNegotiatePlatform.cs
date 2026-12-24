// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Security;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// The contexts of the negotiate API of .NET.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshSystemNegotiatePlatform : ISshNegotiatePlatform
{
	/// <summary>Gets the platform; it holds nothing.</summary>
	public static SshSystemNegotiatePlatform Instance { get; } = new();

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The context owns the authentication.")]
	public ISshGssContext CreateClient(NegotiateAuthenticationClientOptions options) => Create(() => new NegotiateAuthentication(options));

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The context owns the authentication.")]
	public ISshGssContext CreateServer(NegotiateAuthenticationServerOptions options) => Create(() => new NegotiateAuthentication(options));

	// Windows takes the credential when the context is made, and throws for an account that has none.
	private static ISshGssContext Create(Func<NegotiateAuthentication> make)
	{
		try
		{
			return new SshNegotiateContext(make());
		}
		catch (Exception exception) when (SshNegotiateContext.IsUnavailable(exception))
		{
			return new SshUnavailableGssContext();
		}
	}
}
