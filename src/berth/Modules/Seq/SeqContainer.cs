// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Seq;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="SeqContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class SeqContainer(SeqConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Seq endpoint.
	/// </summary>
	/// <returns>The Seq endpoint.</returns>
	public string GetEndpoint() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(SeqBuilder.SEQ_PORT)).ToString();
}
