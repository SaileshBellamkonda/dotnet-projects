// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Azurite;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class AzuriteContainer : DockerContainer
{
	private readonly string _scheme;

	/// <summary>
	/// Initializes a new instance of the <see cref="AzuriteContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public AzuriteContainer(AzuriteConfiguration configuration)
		: base(configuration)
	{
		ArgumentNullException.ThrowIfNull(configuration);

		_scheme = configuration.TlsEnabled ? Uri.UriSchemeHttps : Uri.UriSchemeHttp;
	}

	/// <summary>
	/// Gets the Azurite connection string.
	/// </summary>
	/// <returns>The Azurite connection string.</returns>
	public string GetConnectionString()
	{
		var properties = new Dictionary<string, string>();
		properties.Add("DefaultEndpointsProtocol", _scheme);
		properties.Add("AccountName", AzuriteBuilder.ACCOUNT_NAME);
		properties.Add("AccountKey", AzuriteBuilder.ACCOUNT_KEY);
		properties.Add("BlobEndpoint", GetBlobEndpoint());
		properties.Add("QueueEndpoint", GetQueueEndpoint());
		properties.Add("TableEndpoint", GetTableEndpoint());
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}

	/// <summary>
	/// Gets the blob endpoint.
	/// </summary>
	/// <returns>The Azurite blob endpoint.</returns>
	public string GetBlobEndpoint()
	{
		return new UriBuilder(_scheme, Hostname, GetMappedPublicPort(AzuriteBuilder.BLOB_PORT), AzuriteBuilder.ACCOUNT_NAME).ToString();
	}

	/// <summary>
	/// Gets the queue endpoint.
	/// </summary>
	/// <returns>The Azurite queue endpoint.</returns>
	public string GetQueueEndpoint()
	{
		return new UriBuilder(_scheme, Hostname, GetMappedPublicPort(AzuriteBuilder.QUEUE_PORT), AzuriteBuilder.ACCOUNT_NAME).ToString();
	}

	/// <summary>
	/// Gets the table endpoint.
	/// </summary>
	/// <returns>The Azurite table endpoint.</returns>
	public string GetTableEndpoint()
	{
		return new UriBuilder(_scheme, Hostname, GetMappedPublicPort(AzuriteBuilder.TABLE_PORT), AzuriteBuilder.ACCOUNT_NAME).ToString();
	}
}
