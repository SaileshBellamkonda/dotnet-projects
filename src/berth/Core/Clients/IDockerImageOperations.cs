// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Images;
	using GoldBull.Berth.Models;

	internal interface IDockerImageOperations : IHasListOperations<ImagesListResponse, ImageInspectResponse>, IImageBuildOperations<IImageFromDockerfileConfiguration>
	{
		Task CreateAsync(IImage image, IDockerRegistryAuthenticationConfiguration dockerRegistryAuthConfig, CancellationToken ct = default);

		Task DeleteAsync(IImage image, CancellationToken ct = default);
	}
}
