// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Workflow.Steps.Data.Internal;

internal sealed partial class DatabaseSteps
{
	private const UnixFileMode PERMISSION_BITS =
		UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
		| UnixFileMode.GroupRead | UnixFileMode.GroupWrite | UnixFileMode.GroupExecute
		| UnixFileMode.OtherRead | UnixFileMode.OtherWrite | UnixFileMode.OtherExecute;

	/// <inheritdoc/>
	/// <exception cref="OperationCanceledException">
	/// Thrown, unwrapped, when the <paramref name="cancellationToken"/> is canceled, so the dispatcher can tell an abort or attempt timeout from a step failure.
	/// </exception>
	public async Task<StepResponse<DatabaseExportResultV1>> ExecuteExportV1Async(string command,
		Dictionary<string, object?>? parameters,
		CommandType commandType,
		DatabaseExportFormat format,
		string localPath,
		bool overwrite = false,
		CancellationToken cancellationToken = default)
	{
		ValidateExport(command, format, localPath);

		// The path is checked before anything connects or runs
		ConfinedPathResolver resolver = new(_databaseOptions.AllowedRoots.Where(static root => !string.IsNullOrWhiteSpace(root)));
		string destination = ResolveExportDestination(resolver, localPath, overwrite);
		UnixFileMode? replaced = ModeOf(destination);

		DbProviderFactory factory = GetDbProviderFactory(_databaseOptions.ProviderName);
		_exportCountV1.Add(1);
		long startTimestamp = Stopwatch.GetTimestamp();
		try
		{
			DbConnection connection = factory.CreateConnection()!;
			await using (connection.ConfigureAwait(false))
			{
				await OpenWithoutSecretsAsync(connection, cancellationToken).ConfigureAwait(false);
				DatabaseExportResultV1 result = await WriteExportAsync(
					connection,
					command,
					parameters,
					commandType,
					format,
					() => ResolveExportDestination(resolver, localPath, overwrite),
					destination,
					replaced,
					overwrite,
					cancellationToken).ConfigureAwait(false);
				return new StepResponse<DatabaseExportResultV1>() { Code = StepCode.Success, Data = result };
			}
		}
		finally
		{
			_exportCountV1.Add(-1);
			_exportDurationV1.Record(Stopwatch.GetElapsedTime(startTimestamp).TotalMilliseconds);
		}
	}

	/// <summary>Refuses input that cannot be used, before a path is looked at or a connection is opened.</summary>
	private static void ValidateExport(string command, DatabaseExportFormat format, string localPath)
	{
		if (string.IsNullOrWhiteSpace(command))
		{
			throw new StepFailureException("Database/Export needs a command.", failureDetails: null);
		}

		if (format is not (DatabaseExportFormat.Csv or DatabaseExportFormat.JsonLines))
		{
			throw new StepFailureException("Database/Export writes Csv or JsonLines.", failureDetails: null);
		}

		if (string.IsNullOrWhiteSpace(localPath) || localPath.Contains('\0', StringComparison.Ordinal))
		{
			throw new StepFailureException("Database/Export needs a local path.", failureDetails: null);
		}
	}

	// The refusals name no path: it is in the input, and what a link points to is not the workflow's to read
	private static string ResolveExportDestination(ConfinedPathResolver resolver, string localPath, bool overwrite)
	{
		string destination;
		try
		{
			destination = resolver.Resolve(localPath, ConfinedPathIntent.Write);
		}
		catch (ConfinedPathException refusal)
		{
			throw new StepFailureException($"Database/Export may not use the local path ({refusal.Reason}).", failureDetails: null);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			throw new StepFailureException($"Database/Export could not check the local path ({exception.GetType().Name}).", failureDetails: null);
		}

		// The temporary file lies beside its target, which for a root is outside every root
		if (Path.EndsInDirectorySeparator(destination) || resolver.IsRoot(destination) || Directory.Exists(destination))
		{
			throw new StepFailureException("Database/Export writes no file to a folder or a configured root.", failureDetails: null);
		}

		if (!Directory.Exists(Path.GetDirectoryName(destination)))
		{
			throw new StepFailureException("Database/Export found no folder for the local path.", failureDetails: null);
		}

		return overwrite || !File.Exists(destination)
			? destination
			: throw new StepFailureException("Database/Export found a file at the local path, which it may not replace.", failureDetails: null);
	}

	private static UnixFileMode? ModeOf(string path)
		=> !OperatingSystem.IsWindows() && File.Exists(path) ? File.GetUnixFileMode(path) & PERMISSION_BITS : null;

	/// <summary>Runs the command into a temporary file, which takes the place of the target once the whole result is in it.</summary>
	[SuppressMessage("Security", "CA2100:Review SQL queries for security vulnerabilities", Justification = "The command text and its type come from the step input and are trusted: a workflow author runs it with the rights of the connection. Values go through the parameters.")]
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: whatever the provider throws may quote a row value, so it is replaced.")]
	private async Task<DatabaseExportResultV1> WriteExportAsync(DbConnection connection,
		string command,
		Dictionary<string, object?>? parameters,
		CommandType commandType,
		DatabaseExportFormat format,
		Func<string> resolveAgain,
		string destination,
		UnixFileMode? replaced,
		bool overwrite,
		CancellationToken cancellationToken)
	{
		try
		{
			DbCommand dbCommand = connection.CreateCommand();
			await using (dbCommand.ConfigureAwait(false))
			{
				dbCommand.CommandText = command;
				dbCommand.CommandType = commandType;

				foreach (KeyValuePair<string, object?> param in parameters ?? [])
				{
					DbParameter dbParameter = dbCommand.CreateParameter();
					dbParameter.ParameterName = param.Key;
					dbParameter.Value = ConvertParameterType(param.Value) ?? DBNull.Value;
					_databaseOptions.ConfigureDbParameter?.Invoke(dbParameter);
					dbCommand.Parameters.Add(dbParameter);
				}

				if (_databaseOptions.CommandTimeout is { } commandTimeout)
				{
					dbCommand.CommandTimeout = (int)commandTimeout.TotalSeconds;
				}

				_databaseOptions.ConfigureDbCommand?.Invoke(dbCommand);

				using SHA256 hash = SHA256.Create();
				long rowCount = 0;

				async Task WriteAsync(Stream file, CancellationToken token)
				{
					// Resolved again once the temporary file exists, so that a folder that became a link since the first check gets no content
					if (!string.Equals(resolveAgain(), destination, StringComparison.Ordinal))
					{
						throw new StepFailureException("Database/Export found that the local path changed while the step ran.", failureDetails: null);
					}

					CryptoStream hashed = new(file, hash, CryptoStreamMode.Write, leaveOpen: true);
					await using (hashed.ConfigureAwait(false))
					{
						CappedStream capped = new(hashed, _databaseOptions.MaxExportBytes ?? long.MaxValue, leaveOpen: true);
						await using (capped.ConfigureAwait(false))
						{
							try
							{
								rowCount = await ReadIntoAsync(dbCommand, capped, format, token).ConfigureAwait(false);
							}
							catch (IOException) when (capped.LimitExceeded)
							{
								throw new StepFailureException(
									string.Create(CultureInfo.InvariantCulture, $"Database/Export would write more than {nameof(DatabaseOptions)}.{nameof(DatabaseOptions.MaxExportBytes)} ({_databaseOptions.MaxExportBytes} bytes) and wrote no file."),
									failureDetails: null);
							}
						}

						await hashed.FlushFinalBlockAsync(token).ConfigureAwait(false);
					}
				}

				// No wider than the file it replaces was when the step started, or is now
				long byteCount = await AtomicFileWriter.WriteAsync(
					destination,
					overwrite,
					newFile => (replaced ?? newFile) & (ModeOf(destination) ?? PERMISSION_BITS),
					WriteAsync,
					cancellationToken).ConfigureAwait(false);

				return new DatabaseExportResultV1(rowCount, byteCount, Convert.ToHexStringLower(hash.Hash!));
			}
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (StepFailureException failure)
		{
			_logger.LogException(failure.Message, failure);
			throw;
		}
		catch (Exception ex)
		{
			// No message and no inner exception: a provider can quote row values in both
			StepFailureException failure = new($"Database/Export failed and wrote no file ({DescribeWithoutText(ex)}).", failureDetails: null);
			_logger.LogException(failure.Message, failure);
			throw failure;
		}
	}

	/// <summary>Reads the result of the command into the stream and gives the number of rows.</summary>
	private static async Task<long> ReadIntoAsync(DbCommand command, Stream target, DatabaseExportFormat format, CancellationToken cancellationToken)
	{
		DbDataReader reader = await command.ExecuteReaderAsync(CommandBehavior.SequentialAccess, cancellationToken).ConfigureAwait(false);
		try
		{
			long rows = await ExportWriter.WriteAsync(reader, target, format, cancellationToken).ConfigureAwait(false);

			// A later statement of the command fails only once it is reached, which has to be before the file is in place
			while (await reader.NextResultAsync(cancellationToken).ConfigureAwait(false))
			{
			}

			await reader.DisposeAsync().ConfigureAwait(false);
			return rows;
		}
		catch
		{
			await AbandonAsync(command, reader).ConfigureAwait(false);
			throw;
		}
	}

	// Closing a reader reads the rows that are left, so the command is canceled first
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Suppression justified: the failure that led here is the one to report.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "Suppression justified: nothing here may replace the failure that led here.")]
	private static async Task AbandonAsync(DbCommand command, DbDataReader reader)
	{
		try
		{
			command.Cancel();
		}
		catch (Exception)
		{
			// Not every provider can cancel, and then the rows are read to their end
		}

		try
		{
			await reader.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// A canceled command can report that it was canceled
		}
	}
}
