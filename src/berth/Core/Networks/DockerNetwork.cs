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
	using GoldBull.Berth.Runtimes.Cli;
	using GoldBull.Berth.Runtimes.Selection;

	using JetBrains.Annotations;

	/// <inheritdoc cref="INetwork" />
	[PublicAPI]
	internal sealed class DockerNetwork : Resource, INetwork, IEngineLocalResource
	{
		private readonly TestcontainersClient _client;

		private readonly IContainerRuntime _runtime;

		private readonly Dictionary<string, IContainerRuntime> _mirrors = new(StringComparer.Ordinal);

		private readonly INetworkConfiguration _configuration;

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

			if (runtime.Name == _runtime.Name || _mirrors.ContainsKey(runtime.Name))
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

				_ = await new TestcontainersClient(runtime, _configuration.Logger).Network.CreateAsync(_configuration, cancellationToken)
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

			await base.DisposeAsyncCore()
				.ConfigureAwait(false);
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
