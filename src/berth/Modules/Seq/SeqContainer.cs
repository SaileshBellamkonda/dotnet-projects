// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Modules.Seq;

/// <inheritdoc cref="DockerContainer" />
[PublicAPI]
public sealed class SeqContainer : DockerContainer
{
	/// <summary>
	/// Initializes a new instance of the <see cref="SeqContainer" /> class.
	/// </summary>
	/// <param name="configuration">The container configuration.</param>
	public SeqContainer(SeqConfiguration configuration)
		: base(configuration)
	{
	}

	/// <summary>
	/// Gets the Seq endpoint.
	/// </summary>
	/// <returns>The Seq endpoint.</returns>
	public string GetEndpoint()
	{
		return new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(SeqBuilder.SeqPort)).ToString();
	}
}
