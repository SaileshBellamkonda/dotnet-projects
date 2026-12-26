// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using GoldBull.Berth.Containers;

	using JetBrains.Annotations;

	/// <inheritdoc cref="IConnectionStringProvider" />
	[PublicAPI]
	public interface IConnectionStringProvider<in TContainerEntity, in TConfigurationEntity> : IConnectionStringProvider
		where TContainerEntity : IContainer
		where TConfigurationEntity : IContainerConfiguration
	{
		/// <summary>
		/// Configures the connection string provider.
		/// </summary>
		/// <param name="container">The container instance.</param>
		/// <param name="configuration">The container configuration.</param>
		void Configure(TContainerEntity container, TConfigurationEntity configuration);
	}
}
