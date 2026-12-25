// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Threading;
	using System.Threading.Tasks;
	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Runtimes.Cli;
	using Microsoft.Extensions.Logging;

	/// <summary>
	/// Follows the stdout and stderr of a container and copies the output to an
	/// <see cref="IOutputConsumer" /> until the container stops or the instance is disposed.
	/// </summary>
	internal sealed class AttachedStream : IAsyncDisposable
	{
		// The command that follows a stopped container ends on its own once it has written the rest of the output.
		private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(2);

		private readonly CancellationTokenSource _cts = new CancellationTokenSource();

		private readonly Task _follow;

		private int _disposed;

		/// <summary>
		/// Initializes a new instance of the <see cref="AttachedStream" /> class and starts to follow the output.
		/// </summary>
		/// <param name="containers">The container operations of the runtime.</param>
		/// <param name="id">The container id.</param>
		/// <param name="since">The time from which the output is copied, or <see langword="null" /> for all of it.</param>
		/// <param name="outputConsumer">The stdout and stderr consumer.</param>
		/// <param name="logger">The logger.</param>
		public AttachedStream(IRuntimeContainerOperations containers, string id, DateTimeOffset? since, IOutputConsumer outputConsumer, ILogger logger)
		{
			// The copy operation runs until the instance is disposed. Do not pass the
			// cancellation token of the operation that attached to the container.
			_follow = FollowAsync(containers, id, since, outputConsumer, logger, _cts.Token);
		}

		/// <summary>
		/// Stops following after the remaining output of a stopped container has been copied.
		/// </summary>
		/// <returns>Task that completes when the output is no longer followed.</returns>
		public async Task DrainAsync()
		{
			_ = await Task.WhenAny(_follow, Task.Delay(DrainTimeout))
				.ConfigureAwait(false);

			await DisposeAsync()
				.ConfigureAwait(false);
		}

		/// <inheritdoc />
		public async ValueTask DisposeAsync()
		{
			if (Interlocked.Exchange(ref _disposed, 1) != 0)
			{
				return;
			}

			await _cts.CancelAsync()
				.ConfigureAwait(false);

			await _follow
				.ConfigureAwait(false);

			_cts.Dispose();
		}

		private static async Task FollowAsync(IRuntimeContainerOperations containers, string id, DateTimeOffset? since, IOutputConsumer outputConsumer, ILogger logger, CancellationToken ct)
		{
			try
			{
				var request = new ContainerLogsRequest { Since = since, Follow = true };

				await containers.ReadLogsAsync(id, request, outputConsumer.Stdout, outputConsumer.Stderr, ct)
					.ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (ct.IsCancellationRequested)
			{
				// The instance has been disposed.
			}
			catch (Exception e)
			{
				logger.CanNotReadDockerContainerOutput(id, e);
			}
		}
	}
}
