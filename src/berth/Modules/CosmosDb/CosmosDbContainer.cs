// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.CosmosDb;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="CosmosDbContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class CosmosDbContainer(CosmosDbConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the CosmosDb connection string.
	/// </summary>
	/// <remarks>
	/// The connection string includes the emulator account endpoint and
	/// the default account key permitted by the emulator, which is also
	/// available through <see cref="CosmosDbBuilder.DEFAULT_ACCOUNT_KEY" />.
	/// </remarks>
	/// <returns>The CosmosDb connection string.</returns>
	public string GetConnectionString()
	{
		var properties = new Dictionary<string, string>
		{
			{ "AccountEndpoint", GetAccountEndpoint() },
			{ "AccountKey", CosmosDbBuilder.DEFAULT_ACCOUNT_KEY }
		};
		return string.Join(";", properties.Select(property => string.Join("=", property.Key, property.Value)));
	}

	/// <summary>
	/// Gets the CosmosDb account endpoint.
	/// </summary>
	/// <remarks>
	/// This returns only the account endpoint. Use
	/// <see cref="GetConnectionString" /> when you also need the default
	/// account key permitted by the emulator. For more information, see
	/// <see href="https://learn.microsoft.com/en-us/azure/cosmos-db/emulator">
	/// Azure Cosmos DB emulator documentation
	/// </see>.
	/// </remarks>
	/// <returns>The CosmosDb account endpoint.</returns>
	public string GetAccountEndpoint() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(CosmosDbBuilder.COSMOS_DB_PORT)).ToString();

	/// <summary>
	/// Gets a configured HTTP message handler that automatically trusts the CosmosDb Emulator's certificate.
	/// </summary>
	public HttpMessageHandler HttpMessageHandler => new UriRewriter(Hostname, GetMappedPublicPort(CosmosDbBuilder.COSMOS_DB_PORT));

	/// <summary>
	/// Gets a configured HTTP client that automatically trusts the CosmosDb Emulator's certificate.
	/// </summary>
	public HttpClient HttpClient => new(HttpMessageHandler);

	/// <summary>
	/// Rewrites the HTTP requests to target the running CosmosDb Emulator instance.
	/// </summary>
	/// <remarks>
	/// Initializes a new instance of the <see cref="UriRewriter" /> class.
	/// </remarks>
	/// <param name="hostname">The target hostname.</param>
	/// <param name="port">The target port.</param>
	[method: SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The delegating handler owns and disposes its inner handler.")]
	private sealed class UriRewriter(string hostname, ushort port) : DelegatingHandler(new HttpClientHandler())
	{
		private readonly string _hostname = hostname;

		private readonly ushort _port = port;

		/// <inheritdoc />
		protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
		{
			// A client always sends a request with a URI.
			request.RequestUri = new UriBuilder(Uri.UriSchemeHttp, _hostname, _port, request.RequestUri!.PathAndQuery).Uri;
			return base.SendAsync(request, cancellationToken);
		}
	}
}
