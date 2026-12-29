// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RustFs;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class RustFsContainer : DockerContainer
{
	private readonly RustFsConfiguration _configuration;

	/// <summary>
	/// Initializes a new instance of the <see cref="RustFsContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public RustFsContainer(RustFsConfiguration configuration)
		: base(configuration)
		=> _configuration = configuration;

	/// <summary>
	/// Gets the URL of the S3 API.
	/// </summary>
	/// <returns>The URL.</returns>
	public string GetConnectionString()
		=> new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(RustFsBuilder.RUST_FS_PORT)).ToString();

	/// <summary>
	/// Gets the access key.
	/// </summary>
	/// <value>The access key the server started with.</value>
	public string AccessKey => _configuration.AccessKey;

	/// <summary>
	/// Gets the secret key.
	/// </summary>
	/// <value>The secret key the server started with.</value>
	public string SecretKey => _configuration.SecretKey;
}
