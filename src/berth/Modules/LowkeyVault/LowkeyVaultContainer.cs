// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.LowkeyVault;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class LowkeyVaultContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="LowkeyVaultContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public LowkeyVaultContainer(LowkeyVaultConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the base HTTPS address for the Lowkey Vault service.
	/// </summary>
	/// <returns>The base address URL.</returns>
	public string GetBaseAddress()
	{
		return new UriBuilder(Uri.UriSchemeHttps, Hostname, GetMappedPublicPort(LowkeyVaultBuilder.LowkeyVaultPort)).ToString();
	}

	/// <summary>
	/// Gets the URL used to request the authentication token.
	/// </summary>
	/// <returns>The authentication token URL.</returns>
	[SuppressMessage("Design", "CA1055:URI-like return values should not be strings", Justification = "A Uri would change the public surface of the copied code.")]
	public string GetAuthTokenUrl()
	{
		const string identityAuthTokenUriPath = "/metadata/identity/oauth2/token";
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(LowkeyVaultBuilder.LowkeyVaultTokenPort), identityAuthTokenUriPath).ToString();
	}

	/// <summary>
	/// Gets the default certificate from the Lowkey Vault service.
	/// </summary>
	/// <returns>A collection containing the default <see cref="X509Certificate2" />.</returns>
	public async Task<X509Certificate2Collection> GetCertificateAsync()
	{
		const string defaultCertFilePathUriPath = "/metadata/default-cert/lowkey-vault.p12";

		var requestUri = new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(LowkeyVaultBuilder.LowkeyVaultTokenPort), defaultCertFilePathUriPath).Uri;

		using var httpClient = new HttpClient();

		using var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, requestUri);

		using var httpResponseMessage = await httpClient.SendAsync(httpRequestMessage)
			.ConfigureAwait(false);

		httpResponseMessage.EnsureSuccessStatusCode();

		var certificateBytes = await httpResponseMessage.Content.ReadAsByteArrayAsync()
			.ConfigureAwait(false);

		var certificatePassword = await GetCertificatePasswordAsync()
			.ConfigureAwait(false);

		return X509CertificateLoader.LoadPkcs12Collection(certificateBytes, certificatePassword);
	}

	/// <summary>
	/// Gets the password for the default certificate from the Lowkey Vault service.
	/// </summary>
	/// <returns>The default certificate password.</returns>
	public async Task<string> GetCertificatePasswordAsync()
	{
		const string defaultCertPasswordUriPath = "/metadata/default-cert/password";

		var requestUri = new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(LowkeyVaultBuilder.LowkeyVaultTokenPort), defaultCertPasswordUriPath).Uri;

		using var httpClient = new HttpClient();

		using var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, requestUri);

		using var httpResponseMessage = await httpClient.SendAsync(httpRequestMessage)
			.ConfigureAwait(false);

		httpResponseMessage.EnsureSuccessStatusCode();

		return await httpResponseMessage.Content.ReadAsStringAsync()
			.ConfigureAwait(false);
	}
}
