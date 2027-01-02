// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography.X509Certificates;

using Azure.Core;
using Azure.Identity;

namespace GoldBull.Connections.Azure.Internal;

/// <summary>Makes the Azure.Identity credential of a connection. There is no <c>DefaultAzureCredential</c>: a connection names the one form it uses.</summary>
internal static class AzureCredentials
{
	/// <summary>Makes a credential.</summary>
	/// <param name="settings">What it is made of; the values that a form needs are there.</param>
	/// <returns>The credential.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The credential uses the certificate for as long as it lives.")]
	public static TokenCredential Create(AzureCredentialSettings settings) => settings.Kind switch
	{
		AzureCredentialKind.ManagedIdentity => new ManagedIdentityCredential(settings.ClientId is null
			? ManagedIdentityId.SystemAssigned
			: ManagedIdentityId.FromUserAssignedClientId(settings.ClientId)),
		AzureCredentialKind.WorkloadIdentity => new WorkloadIdentityCredential(Workload(settings)),
		AzureCredentialKind.ClientSecret => new ClientSecretCredential(settings.TenantId, settings.ClientId, settings.ClientSecret),
		_ => new ClientCertificateCredential(settings.TenantId, settings.ClientId, Certificate(settings)),
	};

	// A setting that is absent keeps the value that Azure.Identity reads from the variables of the workload
	private static WorkloadIdentityCredentialOptions Workload(AzureCredentialSettings settings)
	{
		WorkloadIdentityCredentialOptions options = new();
		if (settings.TenantId is not null)
		{
			options.TenantId = settings.TenantId;
		}

		if (settings.ClientId is not null)
		{
			options.ClientId = settings.ClientId;
		}

		return options;
	}

	// The one PEM text holds the certificate and the private key
	private static X509Certificate2 Certificate(AzureCredentialSettings settings) => settings.CertificatePassword is { Length: > 0 } password
		? X509Certificate2.CreateFromEncryptedPem(settings.Certificate, settings.Certificate, password)
		: X509Certificate2.CreateFromPem(settings.Certificate, settings.Certificate);
}
