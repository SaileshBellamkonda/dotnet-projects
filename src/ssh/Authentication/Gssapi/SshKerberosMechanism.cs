// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Security;
using System.Security.Principal;

namespace GoldBull.Ssh.Authentication.Gssapi;

/// <summary>
/// Kerberos V5 (OID 1.2.840.113554.1.2.2) over the negotiate API of .NET.
/// </summary>
/// <remarks>
/// <para>
/// It asks the platform for the <c>Kerberos</c> package by name, never for the default, which can fall back to another
/// mechanism; when that package is not available, a context fails. No channel binding is passed.
/// </para>
/// <para>
/// GSS-API names the server as the host based service <c>host@name</c>. The negotiate API takes a service principal
/// name, so the platform is given <c>host/name</c>, and no other form is tried.
/// </para>
/// <para>
/// The platform gives less than GSS-API: no major and minor status codes and no status text, so an error carries zero
/// codes and a text of this library; and it demands a protection level where GSS-API requests one, so a context that
/// lacks integrity fails instead of completing without it.
/// </para>
/// <para>
/// Specification: RFC 4462 sections 3.4, 7.1 to 7.3.
/// </para>
/// </remarks>
public sealed class SshKerberosMechanism : ISshGssMechanism
{
	private const string PACKAGE = "Kerberos";

	private readonly ISshNegotiatePlatform _platform;

	/// <summary>Initializes a new instance of the <see cref="SshKerberosMechanism"/> class.</summary>
	/// <param name="platform">Where the contexts come from; <see langword="null"/> uses .NET.</param>
	public SshKerberosMechanism(ISshNegotiatePlatform? platform = null) => _platform = platform ?? SshSystemNegotiatePlatform.Instance;

	/// <inheritdoc/>
	public ReadOnlyMemory<byte> Oid => new byte[] { 0x06, 0x09, 0x2A, 0x86, 0x48, 0x86, 0xF7, 0x12, 0x01, 0x02, 0x02 };

	/// <inheritdoc/>
	public ISshGssContext CreateClientContext(SshGssClientContextOptions options)
	{
		ArgumentNullException.ThrowIfNull(options);
		NegotiateAuthenticationClientOptions client = new()
		{
			// Gap AUT-G11.
			Package = PACKAGE,
			TargetName = ServicePrincipalName(options.TargetName),
			RequiredProtectionLevel = ProtectionLevel.Sign,
			RequireMutualAuthentication = options.RequireMutualAuthentication,
		};

		if (options.DelegateCredentials)
		{
			client.AllowedImpersonationLevel = TokenImpersonationLevel.Delegation;
		}

		if (options.Credential is not null)
		{
			client.Credential = options.Credential;
		}

		return _platform.CreateClient(client);
	}

	/// <inheritdoc/>
	public ISshGssContext CreateServerContext() => _platform.CreateServer(new NegotiateAuthenticationServerOptions { Package = PACKAGE });

	// Gap AUT-G10.
	// service@host, the GSS-API form, as service/host, the form NegotiateAuthenticationClientOptions.TargetName takes.
	/// <inheritdoc />
	/// <remarks>Two of them over one platform are the same mechanism: nothing else tells them apart.</remarks>
	public override bool Equals(object? obj) => obj is SshKerberosMechanism other && ReferenceEquals(other._platform, _platform);

	/// <inheritdoc />
	public override int GetHashCode() => _platform.GetHashCode();

	private static string ServicePrincipalName(string hostBasedName)
	{
		int at = hostBasedName.IndexOf('@', StringComparison.Ordinal);

		return at < 0 ? hostBasedName : string.Concat(hostBasedName.AsSpan(0, at), "/", hostBasedName.AsSpan(at + 1));
	}
}
