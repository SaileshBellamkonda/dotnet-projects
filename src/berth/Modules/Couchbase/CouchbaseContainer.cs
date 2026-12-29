// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Couchbase;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed partial class CouchbaseContainer : DockerContainer
{
	private readonly CouchbaseConfiguration _configuration;

	/// <summary>
	/// Initializes a new instance of the <see cref="CouchbaseContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public CouchbaseContainer(CouchbaseConfiguration configuration)
		: base(configuration)
	{
		_configuration = configuration;
		Starting += (_, _) => LogStarting(Logger);
		Started += (_, _) =>
		{
			UriBuilder url = new(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(CouchbaseBuilder.MGMT_PORT));
			LogReady(Logger, url);
		};
	}

	/// <summary>
	/// Gets a list of buckets.
	/// </summary>
	public IEnumerable<CouchbaseBucket> Buckets => _configuration.Buckets;

	/// <summary>
	/// Gets the Couchbase connection string.
	/// </summary>
	/// <returns>The Couchbase connection string.</returns>
	public string GetConnectionString()
	{
		return new UriBuilder("couchbase", Hostname, GetMappedPublicPort(CouchbaseBuilder.KV_PORT)).Uri.Authority;
	}

	[LoggerMessage(Level = LogLevel.Information, Message = "Couchbase container is starting, performing configuration.")]
	private static partial void LogStarting(ILogger logger);

	[LoggerMessage(Level = LogLevel.Information, Message = "Couchbase container is ready! UI available at {Url}.")]
	private static partial void LogReady(ILogger logger, UriBuilder url);
}
