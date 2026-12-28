// Copyright (c) 2019 - 2026 Andre Hofmeister and other authors.
// Licensed under the MIT License. Copied from Testcontainers for .NET 4.17.0 and changed.

#nullable enable

namespace GoldBull.Berth.Clients
{
	using System;
	using System.Diagnostics.CodeAnalysis;
	using System.Threading;
	using System.Threading.Tasks;

	using GoldBull.Berth.Configurations;
	using GoldBull.Berth.Models;
	using GoldBull.Berth.Runtimes.Cli;

	using Microsoft.Extensions.Logging;

	/// <summary>
	/// Copies the stdout and stderr of a container to an <see cref="IOutputConsumer" /> until
	/// the container stops or the instance is disposed.
	/// </summary>
	internal sealed class AttachedStream : IAsyncDisposable
	{
		// The copy of a stopped container ends on its own once all output is written; the limit is for a consumer that hangs.
		private static readonly TimeSpan DrainTimeout = TimeSpan.FromSeconds(30);

		private readonly CancellationTokenSource _cts;

		private readonly Task _copy;

		private int _disposed;

		/// <summary>
		/// Initializes a new instance of the <see cref="AttachedStream" /> class.
		/// </summary>
		/// <param name="copy">The task that copies the output.</param>
		/// <param name="cts">The source that ends the copying; the instance disposes it.</param>
		/// <param name="id">The container id.</param>
		/// <param name="logger">The logger.</param>
		internal AttachedStream(Task copy, CancellationTokenSource cts, string id, ILogger logger)
		{
			_cts = cts;
			_copy = ObserveAsync(copy, id, logger, cts.Token);
		}

		/// <summary>
		/// Starts a container and copies everything it writes from then on.
		/// </summary>
		/// <param name="containers">The container operations of the runtime.</param>
		/// <param name="id">The container id.</param>
		/// <param name="outputConsumer">The stdout and stderr consumer.</param>
		/// <param name="logger">The logger.</param>
		/// <param name="ct">Cancellation token of the start.</param>
		/// <returns>Task that completes when the container has started.</returns>
		public static async Task<AttachedStream> StartAsync(IRuntimeContainerOperations containers, string id, IOutputConsumer outputConsumer, ILogger logger, CancellationToken ct)
		{
			// The copy outlives the start, so it has a token of its own.
			var cts = new CancellationTokenSource();

			try
			{
				var copy = await containers.StartAttachedAsync(id, outputConsumer.Stdout, outputConsumer.Stderr, cts.Token, ct)
					.ConfigureAwait(false);

				return new AttachedStream(copy, cts, id, logger);
			}
			catch
			{
				cts.Dispose();
				throw;
			}
		}

		/// <summary>
		/// Follows the output of a started container. Unlike an attached start, this forwards no signals to it.
		/// </summary>
		/// <param name="containers">The container operations of the runtime.</param>
		/// <param name="id">The container id.</param>
		/// <param name="request">Which part of the output is copied.</param>
		/// <param name="outputConsumer">The stdout and stderr consumer.</param>
		/// <param name="logger">The logger.</param>
		/// <returns>The instance that follows the output.</returns>
		public static AttachedStream Follow(IRuntimeContainerOperations containers, string id, ContainerLogsRequest request, IOutputConsumer outputConsumer, ILogger logger)
		{
			var cts = new CancellationTokenSource();
			return new AttachedStream(containers.ReadLogsAsync(id, request, outputConsumer.Stdout, outputConsumer.Stderr, cts.Token), cts, id, logger);
		}

		/// <summary>
		/// Tells whether a container writes no more, so that its output can be copied to the end.
		/// </summary>
		/// <param name="state">The state of the container, or <see langword="null" /> when it is gone.</param>
		/// <returns><see langword="true" /> unless the container runs.</returns>
		public static bool HasEnded(State? state) => state?.Status is not ("running" or "paused" or "restarting");

		/// <summary>
		/// Stops copying after the remaining output of a stopped container has arrived.
		/// </summary>
		/// <returns>Task that completes when the output is no longer copied.</returns>
		public async Task DrainAsync()
		{
			_ = await Task.WhenAny(_copy, Task.Delay(DrainTimeout))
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

			await _copy
				.ConfigureAwait(false);

			_cts.Dispose();
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Output that cannot be read is logged; it must not fail the container.")]
		private static async Task ObserveAsync(Task copy, string id, ILogger logger, CancellationToken ct)
		{
			try
			{
				await copy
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
