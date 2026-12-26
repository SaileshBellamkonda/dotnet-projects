// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using GoldBull.Berth.Configurations;

	internal interface IBuildKitImageOperations : IImageBuildOperations<IBuildKitImageFromDockerfileConfiguration>;
}
