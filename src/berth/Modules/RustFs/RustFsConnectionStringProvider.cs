// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Modules.RustFs;

/// <summary>
/// Provides the RustFS connection string.
/// </summary>
internal sealed class RustFsConnectionStringProvider : ContainerConnectionStringProvider<RustFsContainer, RustFsConfiguration>
{
	/// <inheritdoc />
	protected override string GetHostConnectionString() => Container.GetConnectionString();
}
