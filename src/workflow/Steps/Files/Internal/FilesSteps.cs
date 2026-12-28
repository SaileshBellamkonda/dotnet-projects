// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;

namespace GoldBull.Workflow.Steps.Files.Internal;

/// <summary>The implementation of <see cref="IFilesSteps"/>.</summary>
/// <param name="options">The options of this registration.</param>
/// <param name="logger">Where a failed step is logged, if anywhere.</param>
/// <param name="meterFactory">Makes the meter of the counters, or <see langword="null"/> for the shared one.</param>
internal sealed partial class FilesSteps(
	FileStepOptions options,
	ILogger<FilesSteps>? logger = null,
	IMeterFactory? meterFactory = null) : IFilesSteps
{
	private readonly Meter _meter = meterFactory?.Create(WorkflowInfrastructureMeter.Instance.Name, "V1") ?? WorkflowInfrastructureMeter.Instance;

	private readonly ConfinedPathResolver _resolver = new(options.AllowedRoots, options.ReadOnlyRoots);

	/// <inheritdoc/>
	public Task<FileReadResultV1> ReadV1Async(FileReadRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Read", "files_read", () => ReadAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileWriteResultV1> WriteV1Async(FileWriteRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Write", "files_write", () => WriteAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileTransferResultV1> CopyV1Async(FileTransferRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Copy", "files_copy", () => TransferAsync(request, move: false, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileTransferResultV1> MoveV1Async(FileTransferRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Move", "files_move", () => TransferAsync(request, move: true, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileDeleteResultV1> DeleteV1Async(FileDeleteRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Delete", "files_delete", () => Task.FromResult(Delete(request)), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileListResultV1> ListV1Async(FileListRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/List", "files_list", () => Task.FromResult(List(request, cancellationToken)), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileHashResultV1> HashV1Async(FileHashRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Hash", "files_hash", () => HashAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileArchiveResultV1> ArchiveV1Async(FileArchiveRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Archive", "files_archive", () => ArchiveAsync(request, cancellationToken), cancellationToken);
	}

	/// <inheritdoc/>
	public Task<FileExtractResultV1> ExtractV1Async(FileExtractRequestV1 request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);
		return RunAsync("Files/Extract", "files_extract", () => ExtractAsync(request, cancellationToken), cancellationToken);
	}

	private string Resolve(string? path, ConfinedPathIntent intent, bool followLastSegment = true)
	{
		// The resolver's own argument errors would reach the workflow as a type name only
		if (string.IsNullOrWhiteSpace(path) || path.Contains('\0', StringComparison.Ordinal))
		{
			throw Refusal.Because("A path is empty or holds a null character.");
		}

		return _resolver.Resolve(path, intent, followLastSegment);
	}

	private async Task<TResult> RunAsync<TResult>(string step, string instrument, Func<Task<TResult>> run, CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		UpDownCounter<long> active = _meter.CreateUpDownCounter<long>($"step.{instrument}.active");
		_meter.CreateCounter<long>($"step.{instrument}.runs").Add(1);
		active.Add(1);
		try
		{
			return await run().ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (Exception exception) when (exception is not (OutOfMemoryException or StackOverflowException))
		{
			_meter.CreateCounter<long>($"step.{instrument}.failures").Add(1);

			// The messages of these name a path or a limit, never content; of any other only the type goes on
			StepFailureException failure = exception switch
			{
				StepFailureException refused => refused,
				ConfinedPathException or IOException or UnauthorizedAccessException => new StepFailureException(exception.Message, exception),
				_ => Refusal.Because($"{step} failed with {exception.GetType().Name}."),
			};
			if (logger is not null)
			{
				LogFailedStep(logger, step, failure.Message);
			}

			throw failure;
		}
		finally
		{
			active.Add(-1);
		}
	}

	[LoggerMessage(EventId = 2101, Level = LogLevel.Warning, Message = "{Step} failed: {Error}")]
	private static partial void LogFailedStep(ILogger logger, string step, string error);
}
