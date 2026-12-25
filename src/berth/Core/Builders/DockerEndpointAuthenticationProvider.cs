// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Builders
{
	using System;
	using System.Threading;
	using System.Threading.Tasks;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Containers;
	using JetBrains.Annotations;

	/// <inheritdoc cref="IDockerEndpointAuthenticationProvider" />
	internal class DockerEndpointAuthenticationProvider : IDockerEndpointAuthenticationProvider
	{
		private static readonly TaskFactory TaskFactory = new TaskFactory(CancellationToken.None, TaskCreationOptions.None, TaskContinuationOptions.None, TaskScheduler.Default);

		[CanBeNull]
		private Exception _cachedException;

		/// <summary>
		/// Exposes the exception that occurred during the last Docker availability check.
		/// </summary>
		[CanBeNull]
		public Exception LastException => _cachedException;

		/// <inheritdoc />
		public virtual bool IsApplicable()
		{
			return false;
		}

		/// <inheritdoc />
		public virtual bool IsAvailable()
		{
			var authConfig = GetAuthConfig();

			if (authConfig == null)
			{
				return false;
			}

			return TaskFactory.StartNew(async () =>
				{
					using (var dockerClient = authConfig.GetDockerClientBuilder(ResourceReaper.DefaultSessionId).Build())
					{
						try
						{
							await dockerClient.System.PingAsync(CancellationToken.None)
								.ConfigureAwait(false);

							_cachedException = null;

							return true;
						}
						catch (Exception e)
						{
							var message = $"Failed to connect to Docker endpoint at '{dockerClient.Options.Endpoint}'.";
							_cachedException = new DockerUnavailableException(message, e);

							return false;
						}
					}
				}, CancellationToken.None)
				.Unwrap()
				.ConfigureAwait(false)
				.GetAwaiter()
				.GetResult();
		}

		/// <inheritdoc />
		public virtual IDockerEndpointAuthenticationConfiguration GetAuthConfig()
		{
			return null;
		}
	}
}
