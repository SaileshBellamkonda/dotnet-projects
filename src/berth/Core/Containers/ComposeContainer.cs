// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Containers
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Cleanup;
	using GoldBull.Berth.Compose;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Runtimes.Cli;

	using JetBrains.Annotations;

	/// <summary>
	/// The running services of a compose project.
	/// </summary>
	/// <remarks>
	/// Publish a port with <c>WithExposedService</c> and reach it from the test host with <see cref="GetServiceHost" />
	/// and <see cref="GetServicePort" />. Disposing removes what was made, unless cleaning up is switched off, in which
	/// case the containers are stopped only.
	/// </remarks>
	[PublicAPI]
	public sealed class ComposeContainer : Resource
	{
		/// <summary>
		/// The label that contains the Docker Compose project name.
		/// </summary>
		public const string ComposeProjectLabel = "com.docker.compose.project";

		/// <summary>
		/// The label that contains the Docker Compose service name.
		/// </summary>
		public const string ComposeServiceLabel = ComposeServiceName.ServiceLabel;

		/// <summary>
		/// The label that contains the number of the container within the Docker Compose service.
		/// </summary>
		public const string ComposeContainerNumberLabel = ComposeServiceName.ContainerNumberLabel;

		private readonly ComposeConfiguration _configuration;

		private readonly Func<CancellationToken, Task<ComposeProject>> _read;

		private readonly Func<ComposeProject, ComposeDeployment> _deploy;

		private ComposeDeployment? _deployment;

		/// <summary>
		/// Initializes a new instance of the <see cref="ComposeContainer" /> class.
		/// </summary>
		/// <param name="configuration">The configuration.</param>
		public ComposeContainer(ComposeConfiguration configuration)
		{
			ArgumentNullException.ThrowIfNull(configuration);

			_configuration = configuration;
			_read = ReadAsync;
			_deploy = project => ComposeDeployment.Create(project, configuration);
		}

		internal ComposeContainer(ComposeConfiguration configuration, Func<CancellationToken, Task<ComposeProject>> read, Func<ComposeProject, ComposeDeployment> deploy)
		{
			_configuration = configuration;
			_read = read;
			_deploy = deploy;
		}

		/// <summary>
		/// Gets the project name.
		/// </summary>
		public string ProjectName => _configuration.ProjectName;

		/// <summary>
		/// Reads the compose files and starts their services in the order of their dependencies.
		/// </summary>
		/// <param name="ct">Cancellation token.</param>
		/// <returns>Task that completes when every service has started.</returns>
		/// <exception cref="ComposeServiceFailedException">A service did not start.</exception>
		/// <exception cref="ComposeServiceNotFoundException">A service that the builder names is not part of the project.</exception>
		/// <exception cref="NotSupportedException">The compose files use something that is not supported.</exception>
		public async Task StartAsync(CancellationToken ct = default)
		{
			using var disposable = await AcquireLockAsync(ct)
				.ConfigureAwait(false);

			await UnsafeCreateAsync(ct)
				.ConfigureAwait(false);
		}

		/// <summary>
		/// Removes the services with their networks and volumes.
		/// </summary>
		/// <param name="ct">Cancellation token.</param>
		/// <returns>Task that completes when they are removed.</returns>
		public async Task StopAsync(CancellationToken ct = default)
		{
			using var disposable = await AcquireLockAsync(ct)
				.ConfigureAwait(false);

			await UnsafeDeleteAsync(ct)
				.ConfigureAwait(false);
		}

		/// <summary>
		/// Gets the host under which the test host reaches an exposed port of the first instance of a service.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="servicePort">The container port.</param>
		/// <returns>The host.</returns>
		public string GetServiceHost(string serviceName, ushort servicePort)
		{
			return GetServiceInstanceHost(serviceName, ComposeServiceName.FirstInstance, servicePort);
		}

		/// <summary>
		/// Gets the host under which the test host reaches an exposed port of one instance of a service.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="instance">The instance, from 1.</param>
		/// <param name="servicePort">The container port.</param>
		/// <returns>The host.</returns>
		public string GetServiceInstanceHost(string serviceName, ushort instance, ushort servicePort)
		{
			ThrowIfServiceNotExposed(serviceName, instance, servicePort);
			return GetServiceInstanceContainer(serviceName, instance).Hostname;
		}

		/// <summary>
		/// Gets the host port of an exposed port of the first instance of a service.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="servicePort">The container port.</param>
		/// <returns>The host port.</returns>
		public ushort GetServicePort(string serviceName, ushort servicePort)
		{
			return GetServiceInstancePort(serviceName, ComposeServiceName.FirstInstance, servicePort);
		}

		/// <summary>
		/// Gets the host port of an exposed port of one instance of a service.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="instance">The instance, from 1.</param>
		/// <param name="servicePort">The container port.</param>
		/// <returns>The host port.</returns>
		public ushort GetServiceInstancePort(string serviceName, ushort instance, ushort servicePort)
		{
			ThrowIfServiceNotExposed(serviceName, instance, servicePort);
			return GetServiceInstanceContainer(serviceName, instance).GetMappedPublicPort(servicePort);
		}

		/// <summary>
		/// Gets the container of the first instance of a service.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <returns>The container.</returns>
		public IContainer GetServiceContainer(string serviceName)
		{
			return GetServiceInstanceContainer(serviceName, ComposeServiceName.FirstInstance);
		}

		/// <summary>
		/// Gets the container of one instance of a service.
		/// </summary>
		/// <param name="serviceName">The service name.</param>
		/// <param name="instance">The instance, from 1.</param>
		/// <returns>The container.</returns>
		/// <exception cref="ComposeServiceNotFoundException">No container of the instance was started.</exception>
		public IContainer GetServiceInstanceContainer(string serviceName, ushort instance)
		{
			return _deployment != null && _deployment.Services.TryGetValue((serviceName, instance), out var container)
				? container
				: throw new ComposeServiceNotFoundException(ComposeServiceName.GetDisplayName(serviceName, instance), ProjectName);
		}

		/// <inheritdoc />
		protected override bool Exists()
		{
			return _deployment != null;
		}

		/// <inheritdoc />
		protected override async Task UnsafeCreateAsync(CancellationToken ct = default)
		{
			ThrowIfLockNotAcquired();

			if (Exists())
			{
				return;
			}

			var project = await _read(ct)
				.ConfigureAwait(false);

			// Kept when the start fails, so that disposing removes what was made.
			_deployment = _deploy(project);

			await _deployment.StartAsync(ct)
				.ConfigureAwait(false);
		}

		/// <inheritdoc />
		protected override async Task UnsafeDeleteAsync(CancellationToken ct = default)
		{
			ThrowIfLockNotAcquired();

			if (_deployment == null)
			{
				return;
			}

			await _deployment.DisposeAsync()
				.ConfigureAwait(false);

			_deployment = null;
		}

		/// <inheritdoc />
		protected override async ValueTask DisposeAsyncCore()
		{
			if (Disposed)
			{
				return;
			}

			await StopAsync()
				.ConfigureAwait(false);

			await base.DisposeAsyncCore()
				.ConfigureAwait(false);
		}

		private async Task<ComposeProject> ReadAsync(CancellationToken ct)
		{
			var runtime = RuntimeProvider.Get(_configuration.Runtime);

			// The container that reads the files, where there is one, is cleaned up like any other.
			await SessionCleanup.StartAsync(_configuration.SessionId, runtime, _configuration.Logger, ct)
				.ConfigureAwait(false);

			var environment = _configuration.Environment ?? new Dictionary<string, string>();

			return await new ComposeReader(runtime, new CliRunner(), _configuration.Labels)
				.ReadAsync(_configuration.ComposeFiles.ToList(), ProjectName, environment, ct)
				.ConfigureAwait(false);
		}

		private void ThrowIfServiceNotExposed(string serviceName, ushort instance, ushort servicePort)
		{
			if (!(_configuration.ExposedServices ?? Enumerable.Empty<ComposeExposedService>()).Any(service => service.ServiceName == serviceName && service.Instance == instance && service.Port == servicePort))
			{
				throw new ComposeServiceNotExposedException(ComposeServiceName.GetDisplayName(serviceName, instance), servicePort);
			}
		}
	}
}
