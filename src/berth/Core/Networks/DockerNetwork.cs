// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Networks
{
	using System;
	using System.Collections.Generic;
	using System.Linq;
	using System.Net;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Cleanup;
	using GoldBull.Berth.Clients;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Networking;
	using GoldBull.Berth.Runtimes.Cli;
	using GoldBull.Berth.Runtimes.Selection;
	using GoldBull.Berth.Runtimes.Windows;
	using GoldBull.Berth.Runtimes.Wsl;
	using GoldBull.Berth.Runtimes.Wslc;

	using JetBrains.Annotations;

	/// <inheritdoc cref="INetwork" />
	[PublicAPI]
	internal sealed class DockerNetwork : Resource, INetwork, IEngineLocalResource
	{
		private readonly TestcontainersClient _client;

		private readonly IContainerRuntime _runtime;

		private readonly Dictionary<string, IContainerRuntime> _mirrors = new(StringComparer.Ordinal);

		private readonly INetworkConfiguration _configuration;

		private readonly Lock _bridgeLock = new();

		private readonly SemaphoreSlim _claimLock = new(1, 1);

		private NetworkBridge? _bridge;

		private NetworkResponse _network = new NetworkResponse();

		/// <summary>
		/// Initializes a new instance of the <see cref="DockerNetwork" /> class.
		/// </summary>
		/// <param name="configuration">The network configuration.</param>
		public DockerNetwork(INetworkConfiguration configuration)
		{
			var runtime = RuntimeProvider.Get(configuration.Runtime);
			_runtime = runtime;
			_client = new TestcontainersClient(runtime, configuration.Logger);
			_configuration = configuration;
		}

		/// <inheritdoc />
		public string Name
		{
			get
			{
				ThrowIfResourceNotFound();
				return _network.Name!; // An existing resource has a name.
			}
		}

		/// <inheritdoc />
		public async Task CreateAsync(CancellationToken ct = default)
		{
			using var disposable = await AcquireLockAsync(ct)
				.ConfigureAwait(false);

			await UnsafeCreateAsync(ct)
				.ConfigureAwait(false);
		}

		/// <inheritdoc />
		public async Task DeleteAsync(CancellationToken ct = default)
		{
			using var disposable = await AcquireLockAsync(ct)
				.ConfigureAwait(false);

			await UnsafeDeleteAsync(ct)
				.ConfigureAwait(false);
		}

		/// <inheritdoc />
		/// <remarks>The network of the same name is made on the engine of the container, unless that engine has one.</remarks>
		public async Task ClaimAsync(IContainerRuntime runtime, CancellationToken cancellationToken = default)
		{
			using var disposable = await AcquireLockAsync(cancellationToken)
				.ConfigureAwait(false);

			if (runtime.Name == _runtime.Name)
			{
				return;
			}

			// Containers that start together must not both make the copy.
			await _claimLock.WaitAsync(cancellationToken)
				.ConfigureAwait(false);

			try
			{
				await MirrorAsync(runtime, cancellationToken)
					.ConfigureAwait(false);
			}
			finally
			{
				_ = _claimLock.Release();
			}
		}

		/// <summary>
		/// Tells whether a container of another engine shares the network with the containers of the engine it was made on.
		/// </summary>
		/// <param name="runtime">The engine of the container.</param>
		/// <returns>
		/// <see langword="true" /> when the two differ and either one is the Windows engine or they are <c>wslc</c> and
		/// <c>wsl</c>.
		/// </returns>
		internal bool IsSharedAcrossEngines(IContainerRuntime runtime)
			=> runtime.Name != _runtime.Name
				&& (runtime.Name == WindowsRuntime.RuntimeName || _runtime.Name == WindowsRuntime.RuntimeName
					|| (IsWslEngine(runtime) && IsWslEngine(_runtime)));

		private static bool IsWslEngine(IContainerRuntime runtime)
			=> runtime.Name is WslcRuntime.RuntimeName or WslRuntime.RuntimeName;

		/// <summary>
		/// Lets the containers of other engines reach a started container, and it them.
		/// </summary>
		/// <param name="member">The container.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
		internal Task JoinAsync(ServiceMember member, CancellationToken cancellationToken = default)
		{
			NetworkBridge bridge;

			lock (_bridgeLock)
			{
				bridge = _bridge ??= new NetworkBridge(Name, HostRoute.Create(_configuration.Logger), _configuration.Labels);
			}

			return bridge.JoinAsync(member, cancellationToken);
		}

		/// <summary>
		/// Removes the stand-ins of a container that stops.
		/// </summary>
		/// <param name="id">The container id.</param>
		/// <param name="cancellationToken">A <see cref="CancellationToken" /> to observe while waiting for the task to complete.</param>
		/// <returns>A <see cref="Task" /> that represents the asynchronous operation.</returns>
		internal Task LeaveAsync(string id, CancellationToken cancellationToken = default)
		{
			NetworkBridge? bridge;

			lock (_bridgeLock)
			{
				bridge = _bridge;
			}

			return bridge?.LeaveAsync(id, cancellationToken) ?? Task.CompletedTask;
		}

		private async Task MirrorAsync(IContainerRuntime runtime, CancellationToken cancellationToken)
		{
			if (_mirrors.ContainsKey(runtime.Name))
			{
				return;
			}

			try
			{
				_ = await runtime.Networks.InspectAsync(Name, cancellationToken)
					.ConfigureAwait(false);
			}
			catch (DockerApiException exception) when (exception.StatusCode == HttpStatusCode.NotFound)
			{
				await SessionCleanup.StartAsync(_configuration.SessionId, runtime, _configuration.Logger, cancellationToken)
					.ConfigureAwait(false);

				_ = await new TestcontainersClient(runtime, _configuration.Logger).Network.CreateAsync(ConfigurationFor(runtime), cancellationToken)
					.ConfigureAwait(false);

				_mirrors.Add(runtime.Name, runtime);
			}
		}

		/// <inheritdoc />
		protected override async ValueTask DisposeAsyncCore()
		{
			if (Disposed)
			{
				return;
			}

			if (!Guid.Empty.Equals(_configuration.SessionId))
			{
				await DeleteAsync()
					.ConfigureAwait(false);
			}

			_claimLock.Dispose();

			await base.DisposeAsyncCore()
				.ConfigureAwait(false);
		}

		// The driver that translates addresses is "nat" on the Windows engine and "bridge" on the others.
		private INetworkConfiguration ConfigurationFor(IContainerRuntime runtime)
		{
			var (from, to) = runtime.Name == WindowsRuntime.RuntimeName
				? (NetworkDriver.Bridge, NetworkDriver.Nat)
				: (NetworkDriver.Nat, NetworkDriver.Bridge);

			return _configuration.Driver.Equals(from)
				? new NetworkConfiguration(_configuration, new NetworkConfiguration(driver: to))
				: _configuration;
		}

		/// <inheritdoc />
		protected override bool Exists()
		{
			return !string.IsNullOrEmpty(_network.ID);
		}

		/// <inheritdoc />
		protected override async Task UnsafeCreateAsync(CancellationToken ct = default)
		{
			ThrowIfLockNotAcquired();

			if (Exists())
			{
				return;
			}

			await SessionCleanup.StartAsync(_configuration.SessionId, _runtime, _configuration.Logger, ct)
				.ConfigureAwait(false);

			await _client.System.LogContainerRuntimeInfoAsync(ct)
				.ConfigureAwait(false);

			string id;

			if (_configuration.Reuse.HasValue && _configuration.Reuse.Value)
			{
				_configuration.Logger.ReusableExperimentalFeature();

				var filters = new FilterByReuseHash(_configuration);

				var reusableNetworks = await _client.Network.GetAllAsync(filters, ct)
					.ConfigureAwait(false);

				var reusableNetwork = reusableNetworks.SingleOrDefault();

				if (reusableNetwork != null)
				{
					_configuration.Logger.ReusableResourceFound();

					id = reusableNetwork.ID!;
				}
				else
				{
					_configuration.Logger.ReusableResourceNotFound();

					id = await _client.Network.CreateAsync(_configuration, ct)
						.ConfigureAwait(false);
				}
			}
			else
			{
				id = await _client.Network.CreateAsync(_configuration, ct)
					.ConfigureAwait(false);
			}

			_network = await _client.Network.ByIdAsync(id, ct)
				.ConfigureAwait(false);
		}

		/// <inheritdoc />
		protected override async Task UnsafeDeleteAsync(CancellationToken ct = default)
		{
			ThrowIfLockNotAcquired();

			if (!Exists())
			{
				return;
			}

			NetworkBridge? bridge;

			lock (_bridgeLock)
			{
				bridge = _bridge;
				_bridge = null;
			}

			// The stand-ins are members of the network, which can only be deleted without them.
			if (bridge is not null)
			{
				await bridge.DisposeAsync()
					.ConfigureAwait(false);
			}

			foreach (var runtime in _mirrors.Values)
			{
				try
				{
					await runtime.Networks.DeleteAsync(Name, CancellationToken.None)
						.ConfigureAwait(false);
				}
				catch (DockerApiException)
				{
					// Ignore exception for resources that do not exist anymore.
				}
			}

			_mirrors.Clear();

			try
			{
				await _client.Network.DeleteAsync(_network.ID!, ct)
					.ConfigureAwait(false);
			}
			catch (DockerApiException)
			{
				// Ignore exception for resources that do not exist anymore.
			}
			finally
			{
				_network = new NetworkResponse();
			}
		}
	}
}
