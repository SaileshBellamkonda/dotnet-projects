// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Connections.Azure.Internal;

/// <summary>The credential forms, the values of <c>Auth:Credential</c>.</summary>
internal enum AzureCredentialKind
{
	ManagedIdentity,
	WorkloadIdentity,
	ClientCertificate,
	ClientSecret,
}

/// <summary>What a credential is made of, read from the settings and the secrets of a connection.</summary>
/// <param name="Kind">The credential form.</param>
/// <param name="TenantId">The tenant, or <see langword="null"/>.</param>
/// <param name="ClientId">The application or identity, or <see langword="null"/>.</param>
/// <param name="ClientSecret">The secret of <see cref="AzureCredentialKind.ClientSecret"/>.</param>
/// <param name="Certificate">The PEM certificate and private key of <see cref="AzureCredentialKind.ClientCertificate"/>.</param>
/// <param name="CertificatePassword">The password of an encrypted private key, or <see langword="null"/>.</param>
internal sealed record AzureCredentialSettings(
	AzureCredentialKind Kind, string? TenantId, string? ClientId, string? ClientSecret, string? Certificate, string? CertificatePassword)
{
	// The record would print its secrets
	public override string ToString() => Kind.ToString();
}
