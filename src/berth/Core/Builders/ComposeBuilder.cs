// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Collections.Generic;
	using System.Diagnostics.CodeAnalysis;
	using System.Globalization;
	using System.IO;
	using System.Linq;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using GoldBull.Berth.Models;

	using JetBrains.Annotations;

	/// <summary>
	/// A fluent builder for the services of compose files.
	/// </summary>
	/// <remarks>
	/// The files are read with <c>docker compose config</c>, and the library itself starts their services through the
	/// container builders, so no engine socket is mounted. A key that is not supported fails by name. <c>WithLabel</c>
	/// labels every container, network and volume, and <c>WithCreateParameterModifier</c> changes every service
	/// container.
	/// </remarks>
	[PublicAPI]
	public sealed class ComposeBuilder : AbstractBuilder<ComposeBuilder, ComposeContainer, CreateContainerParameters, ComposeConfiguration>
	{
		private const string DefaultProjectNamePrefix = "testcontainers-compose";

		private const ushort ProjectNameSuffixLength = 8;

		private const ushort ProjectNameMaxLength = 63;

		private const ushort ProjectNamePrefixMaxLength = ProjectNameMaxLength - ProjectNameSuffixLength - 1;

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeBuilder" /> class.
		/// </summary>
		public ComposeBuilder()
			: this(new ComposeConfiguration())
		{
			DockerResourceConfiguration = Init().DockerResourceConfiguration;
		}

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeBuilder" /> class.
		/// </summary>
		/// <param name="resourceConfiguration">The resource configuration.</param>
		private ComposeBuilder(ComposeConfiguration resourceConfiguration)
			: base(resourceConfiguration)
		{
			DockerResourceConfiguration = resourceConfiguration;
		}

		/// <inheritdoc />
		protected override ComposeConfiguration DockerResourceConfiguration { get; }

		/// <summary>
		/// Adds compose files, in the order in which they override each other. The folder of the first one is the project
		/// folder.
		/// </summary>
		/// <param name="composeFiles">The compose files.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithComposeFile(params string[] composeFiles)
		{
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(composeFiles: composeFiles));
		}

		/// <summary>
		/// Sets a variable for the substitution in the compose files.
		/// </summary>
		/// <param name="name">The name.</param>
		/// <param name="value">The value.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithEnvironment(string name, string value)
		{
			return WithEnvironment(new Dictionary<string, string> { { name, value } });
		}

		/// <summary>
		/// Sets variables for the substitution in the compose files.
		/// </summary>
		/// <param name="environments">The variables.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithEnvironment(IReadOnlyDictionary<string, string> environments)
		{
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(environment: environments));
		}

		/// <summary>
		/// Sets the start of the project name, to which a random suffix is added.
		/// </summary>
		/// <param name="projectNamePrefix">The project name prefix.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithProjectNamePrefix(string projectNamePrefix)
		{
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(projectNamePrefix: projectNamePrefix));
		}

		/// <summary>
		/// Starts only these services, with the services they depend on.
		/// </summary>
		/// <param name="services">The services.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithService(params string[] services)
		{
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(services: services));
		}

		/// <summary>
		/// Runs a service with a number of containers.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="count">The number of containers.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithScaledService(string serviceName, ushort count)
		{
			var scaledServices = new Dictionary<string, ushort> { { serviceName, count } };
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(scaledServices: scaledServices));
		}

		/// <summary>
		/// Publishes a port of the first instance of a service and waits until something listens on it.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="port">The container port.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithExposedService(string serviceName, ushort port)
		{
			return WithExposedServiceInstance(serviceName, ComposeServiceName.FirstInstance, port);
		}

		/// <summary>
		/// Publishes a port of the first instance of a service and waits until it is ready.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="port">The container port.</param>
		/// <param name="waitStrategy">What tells that the service is ready.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithExposedService(string serviceName, ushort port, IWaitForContainerOS waitStrategy)
		{
			return WithExposedServiceInstance(serviceName, ComposeServiceName.FirstInstance, port, waitStrategy);
		}

		/// <summary>
		/// Publishes a port of one instance of a service and waits until something listens on it.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="instance">The instance, from 1.</param>
		/// <param name="port">The container port.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithExposedServiceInstance(string serviceName, ushort instance, ushort port)
		{
			var exposedServices = new[] { new ComposeExposedService(serviceName, instance, port) };
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(exposedServices: exposedServices));
		}

		/// <summary>
		/// Publishes a port of one instance of a service and waits until it is ready.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="instance">The instance, from 1.</param>
		/// <param name="port">The container port.</param>
		/// <param name="waitStrategy">What tells that the service is ready.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WithExposedServiceInstance(string serviceName, ushort instance, ushort port, IWaitForContainerOS waitStrategy)
		{
			return WithExposedServiceInstance(serviceName, instance, port)
				.WaitingForInstance(serviceName, instance, waitStrategy);
		}

		/// <summary>
		/// Waits until the first instance of a service is ready.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="waitStrategy">What tells that the service is ready.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WaitingFor(string serviceName, IWaitForContainerOS waitStrategy)
		{
			return WaitingForInstance(serviceName, ComposeServiceName.FirstInstance, waitStrategy);
		}

		/// <summary>
		/// Waits until one instance of a service is ready.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="instance">The instance, from 1.</param>
		/// <param name="waitStrategy">What tells that the service is ready.</param>
		/// <returns>A configured instance of <see cref="ComposeBuilder" />.</returns>
		public ComposeBuilder WaitingForInstance(string serviceName, ushort instance, IWaitForContainerOS waitStrategy)
		{
			var serviceReadiness = new[] { new ComposeServiceReadiness(serviceName, instance, waitStrategy) };
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(serviceReadiness: serviceReadiness));
		}

		/// <inheritdoc />
		public override ComposeContainer Build()
		{
			Validate();

			var projectName = $"{DockerResourceConfiguration.ProjectNamePrefix ?? DefaultProjectNamePrefix}-{Guid.NewGuid().ToString("D").Substring(0, ProjectNameSuffixLength)}";

			var composeBuilder = Merge(DockerResourceConfiguration, new ComposeConfiguration(projectName: projectName));

			return new ComposeContainer(composeBuilder.DockerResourceConfiguration);
		}

		/// <inheritdoc />
		protected override void Validate()
		{
			base.Validate();

			const string reuseNotSupported = "Reuse cannot be used in conjunction with the Docker Compose builder.";
			_ = Guard.Argument(DockerResourceConfiguration, nameof(DockerResourceConfiguration.Reuse))
				.ThrowIf(argument => argument.Value.Reuse.HasValue && argument.Value.Reuse.Value, argument => new ArgumentException(reuseNotSupported, argument.Name));

			var composeFiles = DockerResourceConfiguration.ComposeFiles?.ToArray() ?? Array.Empty<string>();

			const string composeFileNotSet = "At least one Docker Compose file must be set.";
			_ = Guard.Argument(composeFiles, nameof(DockerResourceConfiguration.ComposeFiles))
				.ThrowIf(argument => argument.Value.Length == 0, argument => new ArgumentException(composeFileNotSet, argument.Name));

			const string composeFileDoesNotExist = "The Docker Compose file '{0}' does not exist.";
			_ = Guard.Argument(composeFiles, nameof(DockerResourceConfiguration.ComposeFiles))
				.ThrowIf(argument => argument.Value.Any(filePath => !File.Exists(filePath)), argument => new FileNotFoundException(string.Format(CultureInfo.CurrentCulture, composeFileDoesNotExist, argument.Value.First(filePath => !File.Exists(filePath)))));

			const string projectNamePrefixInvalid = "The Docker Compose project name prefix must start with a lowercase letter or digit and can only contain lowercase letters, digits, dashes, and underscores.";
			_ = Guard.Argument(DockerResourceConfiguration.ProjectNamePrefix, nameof(DockerResourceConfiguration.ProjectNamePrefix))
				.ThrowIf(argument => argument.Value != null && !RegexPatterns.ComposeProjectName().IsMatch(argument.Value), argument => new ArgumentException(projectNamePrefixInvalid, argument.Name));

			const string projectNamePrefixTooLong = "The Docker Compose project name prefix must not exceed {0} characters, keeping the project name Docker Compose derives from it within the 63-character DNS label limit.";
			_ = Guard.Argument(DockerResourceConfiguration.ProjectNamePrefix, nameof(DockerResourceConfiguration.ProjectNamePrefix))
				.ThrowIf(argument => argument.Value != null && argument.Value.Length > ProjectNamePrefixMaxLength, argument => new ArgumentException(string.Format(CultureInfo.CurrentCulture, projectNamePrefixTooLong, ProjectNamePrefixMaxLength), argument.Name));

			const string serviceInstanceInvalid = "The Docker Compose service instance must be {0} or greater.";
			_ = Guard.Argument(DockerResourceConfiguration.ExposedServices, nameof(DockerResourceConfiguration.ExposedServices))
				.ThrowIf(argument => argument.Value != null && argument.Value.Any(exposedService => exposedService.Instance < ComposeServiceName.FirstInstance), argument => new ArgumentException(string.Format(CultureInfo.CurrentCulture, serviceInstanceInvalid, ComposeServiceName.FirstInstance), argument.Name));

			_ = Guard.Argument(DockerResourceConfiguration.ServiceReadiness, nameof(DockerResourceConfiguration.ServiceReadiness))
				.ThrowIf(argument => argument.Value != null && argument.Value.Any(serviceReadiness => serviceReadiness.Instance < ComposeServiceName.FirstInstance), argument => new ArgumentException(string.Format(CultureInfo.CurrentCulture, serviceInstanceInvalid, ComposeServiceName.FirstInstance), argument.Name));
		}

		/// <inheritdoc />
		protected override ComposeBuilder Clone(IResourceConfiguration<CreateContainerParameters> resourceConfiguration)
		{
			return Merge(DockerResourceConfiguration, new ComposeConfiguration(resourceConfiguration));
		}

		/// <inheritdoc />
		[SuppressMessage("Design", "CA1062:Validate arguments of public methods", Justification = "Only the base builder calls this override, with its own configurations.")]
		protected override ComposeBuilder Merge(ComposeConfiguration oldValue, ComposeConfiguration newValue)
		{
			return new ComposeBuilder(new ComposeConfiguration(oldValue, newValue));
		}
	}
}
