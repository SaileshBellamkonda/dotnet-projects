// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.OpenSearch;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class OpenSearchContainer : DockerContainer
{
	private readonly OpenSearchConfiguration _configuration;

	/// <summary>
	/// Initializes a new instance of the <see cref="OpenSearch" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public OpenSearchContainer(OpenSearchConfiguration configuration)
		: base(configuration)
	{
		_configuration = configuration;
	}

	/// <summary>
	/// Gets the OpenSearch credentials.
	/// </summary>
	/// <returns>The OpenSearch credentials.</returns>
	[SuppressMessage("Design", "CA1024:Use properties where appropriate", Justification = "A property would change the public surface of the copied code.")]
	public NetworkCredential GetCredentials()
	{
		return new NetworkCredential(_configuration.Username, _configuration.Password);
	}

	/// <summary>
	/// Gets the OpenSearch connection string.
	/// </summary>
	/// <returns>The OpenSearch connection string.</returns>
	public string GetConnectionString()
	{
		var schema = _configuration.TlsEnabled.GetValueOrDefault() ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
		return new UriBuilder(schema, Hostname, GetMappedPublicPort(OpenSearchBuilder.OpenSearchRestApiPort)).ToString();
	}
}
