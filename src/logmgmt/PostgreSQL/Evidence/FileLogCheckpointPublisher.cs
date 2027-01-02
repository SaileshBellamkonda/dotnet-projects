// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.LogMgmt.Evidence;

/// <summary>Keeps one line of JSON for each published checkpoint in a file.</summary>
/// <remarks>Put the file where someone who can change the database cannot change it. One host writes a file at a time.</remarks>
/// <param name="path">The path of the file; its folder exists already.</param>
public sealed class FileLogCheckpointPublisher(string path) : ILogCheckpointPublisher
{
	private readonly string _path = string.IsNullOrWhiteSpace(path) ? throw new ArgumentException("The path is empty.", nameof(path)) : path;

	/// <inheritdoc/>
	[SuppressMessage("Performance", "CA1849:Call async methods when in an async method", Justification = "Only Flush(true) writes through to the disk.")]
	public async Task PublishAsync(LogCheckpoint checkpoint, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(checkpoint);

		FileStream stream = new(_path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.Read);
		await using (stream.ConfigureAwait(false))
		{
			// A line that an earlier write left unfinished stays a line of its own.
			bool unfinished = false;
			if (stream.Length > 0)
			{
				stream.Position = stream.Length - 1;
				unfinished = stream.ReadByte() != '\n';
			}

			stream.Position = stream.Length;
			string line = (unfinished ? "\n" : string.Empty)
				+ JsonSerializer.Serialize(checkpoint, LogCheckpointJsonContext.Default.LogCheckpoint) + "\n";
			await stream.WriteAsync(Encoding.UTF8.GetBytes(line), cancellationToken).ConfigureAwait(false);
			stream.Flush(flushToDisk: true);
		}
	}

	/// <inheritdoc/>
	/// <exception cref="InvalidDataException">Thrown when a line is not a checkpoint and not one that a write left unfinished.</exception>
	public async Task<IReadOnlyList<LogCheckpoint>> ReadAsync(CancellationToken cancellationToken = default)
	{
		if (!File.Exists(_path))
		{
			return [];
		}

		List<LogCheckpoint> checkpoints = [];
		int number = 0;
		await foreach (string line in File.ReadLinesAsync(_path, cancellationToken).ConfigureAwait(false))
		{
			number++;
			try
			{
				checkpoints.Add(JsonSerializer.Deserialize(line, LogCheckpointJsonContext.Default.LogCheckpoint)
					?? throw new JsonException());
			}
			catch (JsonException) when (line.StartsWith('{') && !line.EndsWith('}'))
			{
				// Cut short; the checkpoint is published again.
			}
			catch (JsonException)
			{
				// Without the inner exception, which quotes the line.
				throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"Line {number} of the published checkpoints is not a checkpoint."));
			}
		}

		return checkpoints;
	}
}
