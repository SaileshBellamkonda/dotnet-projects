// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Configurations
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Text.Json.Serialization;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Builders;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Images;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Networks;

	using JetBrains.Annotations;

	/// <inheritdoc cref="IContainerConfiguration" />
	[PublicAPI]
	public class ContainerConfiguration : ResourceConfiguration<CreateContainerParameters>, IContainerConfiguration
	{
		// A builder fills the members that are not nullable when it initializes, merges and validates the
		// configuration. A bare instance holds null there and is only the input of a merge.

		/// <summary>
		/// Initializes a new instance of the <see cref="ContainerConfiguration" /> class.
		/// </summary>
		/// <param name="image">The image.</param>
		/// <param name="imagePullPolicy">The image pull policy. The policy gets null if the engine does not have the image.</param>
		/// <param name="name">The name.</param>
		/// <param name="hostname">The hostname.</param>
		/// <param name="macAddress">The MAC address.</param>
		/// <param name="workingDirectory">The working directory.</param>
		/// <param name="entrypoint">The entrypoint.</param>
		/// <param name="command">The command.</param>
		/// <param name="environments">A dictionary of environment variables.</param>
		/// <param name="exposedPorts">A dictionary of exposed ports.</param>
		/// <param name="portBindings">A dictionary of port bindings.</param>
		/// <param name="resourceMappings">A list of resource mappings.</param>
		/// <param name="containers">A list of containers.</param>
		/// <param name="mounts">A list of mounts.</param>
		/// <param name="networks">A list of networks.</param>
		/// <param name="networkAliases">A list of network-scoped aliases.</param>
		/// <param name="extraHosts">A list of extra hosts.</param>
		/// <param name="outputConsumer">The output consumer.</param>
		/// <param name="waitStrategies">The wait strategies.</param>
		/// <param name="startupCallback">The startup callback.</param>
		/// <param name="connectionStringProviderFactory">The connection string provider factory.</param>
		/// <param name="autoRemove">A value indicating whether Docker removes the container after it exits or not.</param>
		/// <param name="privileged">A value indicating whether the privileged flag is set or not.</param>
		/// <param name="pauseSupport">A value indicating whether the container has to support pause.</param>
		public ContainerConfiguration(
			IImage? image = null,
			Func<ImageInspectResponse?, bool>? imagePullPolicy = null,
			string? name = null,
			string? hostname = null,
			string? macAddress = null,
			string? workingDirectory = null,
			IEnumerable<string>? entrypoint = null,
			ComposableEnumerable<string>? command = null,
			IReadOnlyDictionary<string, string>? environments = null,
			IReadOnlyDictionary<string, string>? exposedPorts = null,
			IReadOnlyDictionary<string, string>? portBindings = null,
			IEnumerable<IResourceMapping>? resourceMappings = null,
			IEnumerable<IContainer>? containers = null,
			IEnumerable<IMount>? mounts = null,
			IEnumerable<INetwork>? networks = null,
			IEnumerable<string>? networkAliases = null,
			IEnumerable<string>? extraHosts = null,
			IOutputConsumer? outputConsumer = null,
			IEnumerable<WaitStrategy>? waitStrategies = null,
			Func<IContainer, IContainerConfiguration, CancellationToken, Task>? startupCallback = null,
			Func<IContainer, IContainerConfiguration, IConnectionStringProvider>? connectionStringProviderFactory = null,
			bool? autoRemove = null,
			bool? privileged = null,
			bool? pauseSupport = null)
		{
			AutoRemove = autoRemove;
			Privileged = privileged;
			PauseSupport = pauseSupport;
			Image = image!;
			ImagePullPolicy = imagePullPolicy!;
			Name = name;
			Hostname = hostname;
			MacAddress = macAddress;
			WorkingDirectory = workingDirectory;
			Entrypoint = entrypoint!;
			Command = command!;
			Environments = environments!;
			ExposedPorts = exposedPorts!;
			PortBindings = portBindings!;
			ResourceMappings = resourceMappings!;
			Containers = containers!;
			Mounts = mounts!;
			Networks = networks!;
			NetworkAliases = networkAliases!;
			ExtraHosts = extraHosts!;
			OutputConsumer = outputConsumer!;
			WaitStrategies = waitStrategies!;
			StartupCallback = startupCallback!;
			ConnectionStringProviderFactory = connectionStringProviderFactory;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ContainerConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public ContainerConfiguration(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
			: base(resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ContainerConfiguration" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The Docker resource configuration.</param>
		public ContainerConfiguration(IContainerConfiguration resourceConfiguration)
			: this(new ContainerConfiguration(), resourceConfiguration)
		{
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ContainerConfiguration" /> class.
		/// </summary>
		/// <param name="oldValue">The old Docker resource configuration.</param>
		/// <param name="newValue">The new Docker resource configuration.</param>
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "Only the builder calls this constructor, with its own configurations.")]
		public ContainerConfiguration(IContainerConfiguration oldValue, IContainerConfiguration newValue)
			: base(oldValue, newValue)
		{
			Image = BuildConfiguration.Combine(oldValue.Image, newValue.Image);
			ImagePullPolicy = BuildConfiguration.Combine(oldValue.ImagePullPolicy, newValue.ImagePullPolicy);
			Name = BuildConfiguration.Combine(oldValue.Name, newValue.Name);
			Hostname = BuildConfiguration.Combine(oldValue.Hostname, newValue.Hostname);
			MacAddress = BuildConfiguration.Combine(oldValue.MacAddress, newValue.MacAddress);
			WorkingDirectory = BuildConfiguration.Combine(oldValue.WorkingDirectory, newValue.WorkingDirectory);
			Entrypoint = BuildConfiguration.Combine<IEnumerable<string>>(oldValue.Entrypoint, newValue.Entrypoint);
			Command = BuildConfiguration.Combine(oldValue.Command, newValue.Command);
			Environments = BuildConfiguration.Combine(oldValue.Environments, newValue.Environments);
			ExposedPorts = BuildConfiguration.Combine(oldValue.ExposedPorts, newValue.ExposedPorts);
			PortBindings = BuildConfiguration.Combine(oldValue.PortBindings, newValue.PortBindings);
			ResourceMappings = BuildConfiguration.Combine(oldValue.ResourceMappings, newValue.ResourceMappings);
			Containers = BuildConfiguration.Combine(oldValue.Containers, newValue.Containers);
			Mounts = BuildConfiguration.Combine(oldValue.Mounts, newValue.Mounts);
			Networks = BuildConfiguration.Combine(oldValue.Networks, newValue.Networks);
			NetworkAliases = BuildConfiguration.Combine(oldValue.NetworkAliases, newValue.NetworkAliases);
			ExtraHosts = BuildConfiguration.Combine(oldValue.ExtraHosts, newValue.ExtraHosts);
			OutputConsumer = BuildConfiguration.Combine(oldValue.OutputConsumer, newValue.OutputConsumer);
			WaitStrategies = BuildConfiguration.Combine<IEnumerable<WaitStrategy>>(oldValue.WaitStrategies, newValue.WaitStrategies);
			StartupCallback = BuildConfiguration.Combine(oldValue.StartupCallback, newValue.StartupCallback);
			ConnectionStringProviderFactory = BuildConfiguration.Combine(oldValue.ConnectionStringProviderFactory, newValue.ConnectionStringProviderFactory);
			AutoRemove = (oldValue.AutoRemove.HasValue && oldValue.AutoRemove.Value) || (newValue.AutoRemove.HasValue && newValue.AutoRemove.Value);
			Privileged = (oldValue.Privileged.HasValue && oldValue.Privileged.Value) || (newValue.Privileged.HasValue && newValue.Privileged.Value);
			PauseSupport = (oldValue.PauseSupport.HasValue && oldValue.PauseSupport.Value) || (newValue.PauseSupport.HasValue && newValue.PauseSupport.Value);
		}

		/// <inheritdoc />
		[JsonIgnore]
		public bool? AutoRemove { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public bool? Privileged { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public bool? PauseSupport { get; }

		/// <inheritdoc />
		public IImage Image { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public Func<ImageInspectResponse?, bool> ImagePullPolicy { get; } = null!;

		/// <inheritdoc />
		public string? Name { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public string? Hostname { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public string? MacAddress { get; }

		/// <inheritdoc />
		[JsonIgnore]
		public string? WorkingDirectory { get; }

		/// <inheritdoc />
		public IEnumerable<string> Entrypoint { get; } = null!;

		/// <inheritdoc />
		public ComposableEnumerable<string> Command { get; } = null!;

		/// <inheritdoc />
		public IReadOnlyDictionary<string, string> Environments { get; } = null!;

		/// <inheritdoc />
		public IReadOnlyDictionary<string, string> ExposedPorts { get; } = null!;

		/// <inheritdoc />
		public IReadOnlyDictionary<string, string> PortBindings { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IEnumerable<IResourceMapping> ResourceMappings { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IEnumerable<IContainer> Containers { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IEnumerable<IMount> Mounts { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IEnumerable<INetwork> Networks { get; } = null!;

		/// <inheritdoc />
		public IEnumerable<string> NetworkAliases { get; } = null!;

		/// <inheritdoc />
		[JsonConverter(typeof(JsonIgnoreRuntimeExtraHosts))]
		public IEnumerable<string> ExtraHosts { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IOutputConsumer OutputConsumer { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public IEnumerable<WaitStrategy> WaitStrategies { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public Func<IContainer, IContainerConfiguration, CancellationToken, Task> StartupCallback { get; } = null!;

		/// <inheritdoc />
		[JsonIgnore]
		public Func<IContainer, IContainerConfiguration, IConnectionStringProvider>? ConnectionStringProviderFactory { get; }
	}
}
