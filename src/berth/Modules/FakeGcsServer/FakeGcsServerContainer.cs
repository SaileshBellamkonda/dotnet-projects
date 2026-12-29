// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.FakeGcsServer;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="FakeGcsServerContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class FakeGcsServerContainer(FakeGcsServerConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the FakeGcsServer connection string.
	/// </summary>
	/// <returns>The FakeGcsServer connection string.</returns>
	public string GetConnectionString() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(FakeGcsServerBuilder.FAKE_GCS_SERVER_PORT), "/storage/v1/").ToString();
}
