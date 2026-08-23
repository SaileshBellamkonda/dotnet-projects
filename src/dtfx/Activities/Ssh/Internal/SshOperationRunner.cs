// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Runs one operation of the SSH or SFTP activities over a connection of its own: it builds the connection, verifies the host key,
/// connects, runs the operation, maps every failure to a <see cref="DurableTaskFailureException"/> and records the telemetry.
/// </summary>
/// <remarks>
/// No cancellation token reaches an activity method of these contracts, so the connect runs with <see cref="CancellationToken.None"/> and
/// is bounded only by <see cref="SshOptions.ConnectionTimeout"/>.
/// </remarks>
internal static class SshOperationRunner
{
	/// <summary>
	/// Runs <paramref name="operation"/> on a connected client.
	/// </summary>
	/// <typeparam name="TClient">The type of the client: an SSH or an SFTP client.</typeparam>
	/// <typeparam name="TResult">The type of the result of the operation.</typeparam>
	/// <param name="options">The configured connection options.</param>
	/// <param name="connection">The override of the target in the request, or <see langword="null"/>.</param>
	/// <param name="logger">The logger of the activities, or <see langword="null"/>.</param>
	/// <param name="createClient">Creates the client, not yet connected; it is disposed after the run.</param>
	/// <param name="operation">The operation to run on the connected client.</param>
	/// <param name="runCounter">Counts the runs.</param>
	/// <param name="failureCounter">Counts the failed runs.</param>
	/// <param name="activeCounter">Counts the runs in progress.</param>
	/// <param name="durationHistogram">Records the duration of each run in milliseconds.</param>
	/// <param name="onConnectionFailure">Turns a failure into a result instead of throwing it, or <see langword="null"/> to throw. A <see cref="DurableTaskFailureException"/> thrown by the factory or the operation is always thrown.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the result of the operation, or of <paramref name="onConnectionFailure"/>.</returns>
	/// <exception cref="DurableTaskFailureException">Thrown when the run fails and <paramref name="onConnectionFailure"/> does not apply.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types",
		Justification = "General exception handling is required so every SSH.NET and filesystem failure mode is converted to a DurableTaskFailureException for DTFx orchestration error handling.")]
	public static async Task<TResult> RunAsync<TClient, TResult>(
		SshOptions options,
		SshConnectionOverrideV1? connection,
		ILogger? logger,
		Func<ConnectionInfo, TClient> createClient,
		Func<TClient, SshConnectionContext, Task<TResult>> operation,
		Counter<long> runCounter,
		Counter<long> failureCounter,
		UpDownCounter<long> activeCounter,
		Histogram<double> durationHistogram,
		Func<Exception, TResult>? onConnectionFailure = null)
		where TClient : IBaseClient
	{
		activeCounter.Add(1);
		runCounter.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();

		SshConnectionContext? context = null;
		try
		{
			context = SshConnectionFactory.Create(options, connection, logger);

			using TClient client = createClient(context.ConnectionInfo);
			client.KeepAliveInterval = options.KeepAliveInterval;
			client.HostKeyReceived += context.OnHostKeyReceived;
			try
			{
				await client.ConnectAsync(CancellationToken.None).ConfigureAwait(false);
				return await operation(client, context).ConfigureAwait(false);
			}
			finally
			{
				client.HostKeyReceived -= context.OnHostKeyReceived;
			}
		}
		catch (SshConnectionException ex) when (context?.HostKeyRejectionReason is not null)
		{
			// SSH.NET reports a rejected host key only as a generic connection failure; the real reason is
			// recovered from the context that observed it in SshConnectionContext.OnHostKeyReceived.
			failureCounter.Add(1);
			logger?.LogException(context.HostKeyRejectionReason, ex);
			DurableTaskFailureException failure = new(context.HostKeyRejectionReason, ex);
			return onConnectionFailure is not null ? onConnectionFailure(failure) : throw failure;
		}
		catch (DurableTaskFailureException)
		{
			// Already shaped by SshConnectionFactory or the operation itself; never re-wrap, and never route a
			// configuration failure through onConnectionFailure.
			failureCounter.Add(1);
			throw;
		}
		catch (Exception ex)
		{
			failureCounter.Add(1);
			logger?.LogException(ex.Message, ex);
			return onConnectionFailure is not null ? onConnectionFailure(ex) : throw new DurableTaskFailureException(ex.Message, ex);
		}
		finally
		{
			context?.Dispose();
			activeCounter.Add(-1);
			durationHistogram.Record(Stopwatch.GetElapsedTime(startTimestamp, Stopwatch.GetTimestamp()).TotalMilliseconds);
		}
	}

	/// <summary>Awaits the execution of a remote command and replaces the exception of a command timeout.</summary>
	/// <param name="execution">The running execution of the command.</param>
	/// <param name="host">The host the command runs on.</param>
	/// <param name="commandTimeout">The timeout of the command.</param>
	/// <param name="commandNumber">The 1-based position of the command in a script, or <see langword="null"/> for a single command.</param>
	/// <returns>A task that completes when the command has ended.</returns>
	/// <exception cref="TimeoutException">Thrown when the command times out. The message names the host and the timeout only.</exception>
	/// <remarks>
	/// The message of the SSH.NET timeout exception repeats the whole command line, which can carry secrets, so that exception is
	/// neither kept as the cause nor logged.
	/// </remarks>
	[SuppressMessage("Usage", "VSTHRD003:Avoid awaiting foreign Tasks", Justification = "The task is the command execution started by the caller on the same asynchronous path.")]
	public static async Task AwaitCommandAsync(Task execution, string host, TimeSpan commandTimeout, int? commandNumber)
	{
		try
		{
			await execution.ConfigureAwait(false);
		}
		catch (SshOperationTimeoutException)
		{
			throw new TimeoutException(SshFailureMessages.CommandTimedOut(host, commandTimeout, commandNumber));
		}
	}
}
