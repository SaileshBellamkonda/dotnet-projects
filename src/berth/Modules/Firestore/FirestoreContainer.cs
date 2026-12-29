// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.Firestore;

/// <inheritdoc cref="DockerContainer" />
/// <summary>
/// Initializes a new instance of the <see cref="FirestoreContainer" /> class.
/// </summary>
/// <param name="configuration">The container configuration.</param>
[PublicAPI]
public sealed class FirestoreContainer(FirestoreConfiguration configuration) : DockerContainer(configuration)
{
	/// <summary>
	/// Gets the Firestore emulator endpoint.
	/// </summary>
	/// <returns>The Firestore emulator endpoint.</returns>
	public string GetEmulatorEndpoint() => new UriBuilder(Uri.UriSchemeHttp, Hostname, GetMappedPublicPort(FirestoreBuilder.FIRESTORE_PORT)).ToString();
}
