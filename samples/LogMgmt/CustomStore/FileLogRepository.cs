// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.LogMgmt.CustomStore;

/// <summary>
/// A log store in plain files: one JSON line for each entry, in a file for each application and UTC day. The log service
/// needs nothing more of a store than <see cref="ILogRepository"/>.
/// </summary>
/// <remarks>For one process. Old entries are removed by deleting the files of old days.</remarks>
internal sealed class FileLogRepository(string directory) : ILogRepository, IDisposable
{
	// The service calls the store from many requests at once.
	private readonly SemaphoreSlim _writing = new(1, 1);

	public Task WriteAsync(LogEntry logEntry, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(logEntry);

		return WriteAsync([logEntry], cancellationToken);
	}

	public async Task WriteAsync(IReadOnlyList<LogEntry> logEntries, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(logEntries);

		await _writing.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			// Only ids and dates make the path: nothing a caller wrote as text.
			foreach (IGrouping<(Guid Application, DateTime Day), LogEntry> file in logEntries
				.GroupBy(static entry => (entry.ApplicationId, entry.Timestamp.UtcDateTime.Date)))
			{
				DirectoryInfo folder = System.IO.Directory.CreateDirectory(Path.Combine(directory, file.Key.Application.ToString("D")));
				string name = file.Key.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".jsonl";
				await File.AppendAllLinesAsync(
					Path.Combine(folder.FullName, name), file.Select(static entry => JsonSerializer.Serialize(entry)), cancellationToken)
					.ConfigureAwait(false);
			}
		}
		finally
		{
			_ = _writing.Release();
		}
	}

	public void Dispose() => _writing.Dispose();
}
