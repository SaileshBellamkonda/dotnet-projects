// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Volumes
{
	using System;
	using System.Linq;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Clients;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Runtimes.Cli;

	using JetBrains.Annotations;

	/// <inheritdoc cref="IVolume" />
	[PublicAPI]
	internal sealed class DockerVolume : Resource, IVolume
	{
		private readonly TestcontainersClient _client;

		private readonly IVolumeConfiguration _configuration;

		private VolumeResponse _volume = new VolumeResponse();

		/// <summary>
		/// Initializes a new instance of the <see cref="DockerVolume" /> class.
		/// </summary>
		/// <param name="configuration">The volume configuration.</param>
		public DockerVolume(IVolumeConfiguration configuration)
		{
			_client = new TestcontainersClient(RuntimeProvider.Get(configuration.Runtime), configuration.Logger);
			_configuration = configuration;
		}

		/// <inheritdoc />
		public string Name
		{
			get
			{
				ThrowIfResourceNotFound();
				return _volume.Name!; // An existing resource has a name.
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
			return !string.IsNullOrEmpty(_volume.Name);
		}

		/// <inheritdoc />
		protected override async Task UnsafeCreateAsync(CancellationToken ct = default)
		{
			ThrowIfLockNotAcquired();

			if (Exists())
			{
				return;
			}

			await _client.System.LogContainerRuntimeInfoAsync(ct)
				.ConfigureAwait(false);

			string id;

			if (_configuration.Reuse.HasValue && _configuration.Reuse.Value)
			{
				_configuration.Logger.ReusableExperimentalFeature();

				var filters = new FilterByReuseHash(_configuration);

				var reusableVolumes = await _client.Volume.GetAllAsync(filters, ct)
					.ConfigureAwait(false);

				var reusableVolume = reusableVolumes.SingleOrDefault();

				if (reusableVolume != null)
				{
					_configuration.Logger.ReusableResourceFound();

					id = reusableVolume.Name!;
				}
				else
				{
					_configuration.Logger.ReusableResourceNotFound();

					id = await _client.Volume.CreateAsync(_configuration, ct)
						.ConfigureAwait(false);
				}
			}
			else
			{
				id = await _client.Volume.CreateAsync(_configuration, ct)
					.ConfigureAwait(false);
			}

			_volume = await _client.Volume.ByIdAsync(id, ct)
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

			try
			{
				await _client.Volume.DeleteAsync(Name, ct)
					.ConfigureAwait(false);
			}
			catch (DockerApiException)
			{
				// Ignore exception for resources that do not exist anymore.
			}
			finally
			{
				_volume = new VolumeResponse();
			}
		}
	}
}
