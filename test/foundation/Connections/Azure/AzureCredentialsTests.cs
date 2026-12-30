// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

using Azure.Core;
using Azure.Identity;

using GoldBull.Connections.Azure.Internal;

namespace GoldBull.Connections.Azure;

/// <summary>Each credential form makes the credential of Azure.Identity that is named after it. Nothing here asks for a token.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureCredentialsTests
{
	private const string TENANT = "11111111-2222-3333-4444-555555555555";

	[Theory]
	[InlineData(nameof(AzureCredentialKind.ManagedIdentity), null, typeof(ManagedIdentityCredential))]
	[InlineData(nameof(AzureCredentialKind.ManagedIdentity), TENANT, typeof(ManagedIdentityCredential))]
	[InlineData(nameof(AzureCredentialKind.WorkloadIdentity), null, typeof(WorkloadIdentityCredential))]
	[InlineData(nameof(AzureCredentialKind.WorkloadIdentity), TENANT, typeof(WorkloadIdentityCredential))]
	[InlineData(nameof(AzureCredentialKind.ClientSecret), TENANT, typeof(ClientSecretCredential))]
	public void Create_MakesTheCredentialOfTheForm(string kind, string? id, Type expected)
	{
		TokenCredential credential = AzureCredentials.Create(
			new AzureCredentialSettings(Enum.Parse<AzureCredentialKind>(kind), id, id, "secret", null, null));

		Assert.IsType(expected, credential);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("pem-password")]
	public void Create_WithACertificate_ReadsTheCertificateAndItsKeyFromOnePem(string? password)
	{
		TokenCredential credential = AzureCredentials.Create(
			new AzureCredentialSettings(AzureCredentialKind.ClientCertificate, TENANT, TENANT, null, Pem(password), password));

		_ = Assert.IsType<ClientCertificateCredential>(credential);
	}

	[Fact]
	public void Settings_AsText_HoldNoSecret()
	{
		AzureCredentialSettings settings = new(AzureCredentialKind.ClientSecret, TENANT, TENANT, "Zq9Mark", "Zq9Mark", "Zq9Mark");

		Assert.DoesNotContain("Zq9Mark", settings.ToString(), StringComparison.Ordinal);
	}

	private static string Pem(string? password)
	{
		using RSA key = RSA.Create(2048);
		CertificateRequest request = new("CN=test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
		using X509Certificate2 certificate = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));
		string privateKey = password is null
			? key.ExportPkcs8PrivateKeyPem()
			: key.ExportEncryptedPkcs8PrivateKeyPem(password, new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 1000));
		return certificate.ExportCertificatePem() + "\n" + privateKey;
	}
}
