// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients;

internal interface IDockerImageOperations : IHasListOperations<ImagesListResponse, ImageInspectResponse>, IImageBuildOperations<IImageFromDockerfileConfiguration>
{
	Task CreateAsync(IImage image, IDockerRegistryAuthenticationConfiguration dockerRegistryAuthConfig, CancellationToken ct = default);

	Task DeleteAsync(IImage image, CancellationToken ct = default);
}
