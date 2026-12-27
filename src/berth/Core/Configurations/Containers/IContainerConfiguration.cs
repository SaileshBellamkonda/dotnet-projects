// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Collections.Generic;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Images;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Networks;

	using JetBrains.Annotations;

	/// <summary>
	/// A container configuration.
	/// </summary>
	[PublicAPI]
	public interface IContainerConfiguration : IResourceConfiguration<CreateContainerParameters>
	{
		/// <summary>
		/// Gets a value indicating whether Docker removes the container after it exits or not.
		/// </summary>
		bool? AutoRemove { get; }

		/// <summary>
		/// Gets a value indicating whether the privileged flag is set or not.
		/// </summary>
		bool? Privileged { get; }

		/// <summary>
		/// Gets a value indicating whether the container has to support pause.
		/// </summary>
		/// <value><see langword="true" /> when the builder declared it.</value>
		bool? PauseSupport { get; }

		/// <summary>
		/// Gets the image.
		/// </summary>
		IImage Image { get; }

		/// <summary>
		/// Gets the image pull policy.
		/// </summary>
		/// <remarks>
		/// The policy gets null if the engine does not have the image.
		/// </remarks>
		Func<ImageInspectResponse?, bool> ImagePullPolicy { get; }

		/// <summary>
		/// Gets the name.
		/// </summary>
		string? Name { get; }

		/// <summary>
		/// Gets the hostname.
		/// </summary>
		string? Hostname { get; }

		/// <summary>
		/// Gets the MAC address.
		/// </summary>
		string? MacAddress { get; }

		/// <summary>
		/// Gets the working directory.
		/// </summary>
		string? WorkingDirectory { get; }

		/// <summary>
		/// Gets the entrypoint.
		/// </summary>
		IEnumerable<string> Entrypoint { get; }

		/// <summary>
		/// Gets the command.
		/// </summary>
		ComposableEnumerable<string> Command { get; }

		/// <summary>
		/// Gets a dictionary of environment variables.
		/// </summary>
		IReadOnlyDictionary<string, string> Environments { get; }

		/// <summary>
		/// Gets a dictionary of exposed ports.
		/// </summary>
		IReadOnlyDictionary<string, string> ExposedPorts { get; }

		/// <summary>
		/// Gets a dictionary of port bindings.
		/// </summary>
		IReadOnlyDictionary<string, string> PortBindings { get; }

		/// <summary>
		/// Gets a list of resource mappings.
		/// </summary>
		IEnumerable<IResourceMapping> ResourceMappings { get; }

		/// <summary>
		/// Gets a list of dependent containers.
		/// </summary>
		IEnumerable<IContainer> Containers { get; }

		/// <summary>
		/// Gets a list of dependent mounts.
		/// </summary>
		IEnumerable<IMount> Mounts { get; }

		/// <summary>
		/// Gets a list of dependent networks.
		/// </summary>
		IEnumerable<INetwork> Networks { get; }

		/// <summary>
		/// Gets a list of network-scoped aliases.
		/// </summary>
		IEnumerable<string> NetworkAliases { get; }

		/// <summary>
		/// Gets a list of extra hosts.
		/// </summary>
		IEnumerable<string> ExtraHosts { get; }

		/// <summary>
		/// Gets the output consumer.
		/// </summary>
		IOutputConsumer OutputConsumer { get; }

		/// <summary>
		/// Gets the wait strategies.
		/// </summary>
		IEnumerable<WaitStrategy> WaitStrategies { get; }

		/// <summary>
		/// Gets the startup callback.
		/// </summary>
		Func<IContainer, IContainerConfiguration, CancellationToken, Task> StartupCallback { get; }

		/// <summary>
		/// Gets the connection string provider factory.
		/// </summary>
		Func<IContainer, IContainerConfiguration, IConnectionStringProvider>? ConnectionStringProviderFactory { get; }
	}
}
