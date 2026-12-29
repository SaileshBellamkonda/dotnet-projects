// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Ssh.Recording;

// Retention.
// Specification: none (GoldBull design).
public sealed partial class SshSessionRecorder
{
	/// <summary>Removes the recordings older than the retention, all parts of each together.</summary>
	/// <remarks>
	/// The age of a recording is counted from its last frame. Nothing is removed without a retention. A recording that
	/// this recorder is still writing is kept, and so is one without a readable part.
	/// </remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the number of recordings removed.</returns>
	public async ValueTask<int> ApplyRetentionAsync(CancellationToken cancellationToken = default)
	{
		if (_storage is null || _options.Retention is not { } retention)
		{
			return 0;
		}

		Dictionary<string, SortedList<int, string>> recordings = new(StringComparer.Ordinal);

		await foreach (string name in _storage.ListPartsAsync(cancellationToken).ConfigureAwait(false))
		{
			if (TryParseName(name, out string id, out int part))
			{
				if (!recordings.TryGetValue(id, out SortedList<int, string>? parts))
				{
					recordings[id] = parts = [];
				}

				parts[part] = name;
			}
		}

		DateTimeOffset oldest = _time.GetUtcNow() - retention;
		int removed = 0;

		foreach ((string id, SortedList<int, string> parts) in recordings)
		{
			if (_running.ContainsKey(id)
				|| await LastWrittenAsync(parts, cancellationToken).ConfigureAwait(false) is not { } last
				|| last >= oldest)
			{
				continue;
			}

			// In their order, so that what dates the recording goes last if this is broken off.
			foreach (string name in parts.Values)
			{
				await _storage.DeletePartAsync(name, cancellationToken).ConfigureAwait(false);
			}

			removed++;
		}

		return removed;
	}

	// The time of the last frame of the newest part that can be read.
	private async ValueTask<DateTimeOffset?> LastWrittenAsync(SortedList<int, string> parts, CancellationToken cancellationToken)
	{
		for (int index = parts.Count - 1; index >= 0; index--)
		{
			Stream part = await _storage!.OpenPartAsync(parts.GetValueAtIndex(index), cancellationToken).ConfigureAwait(false);

			await using (part.ConfigureAwait(false))
			{
				if (await SshRecordingReader.LastWrittenAsync(part, cancellationToken).ConfigureAwait(false) is { } last)
				{
					return last;
				}
			}
		}

		return null;
	}

	internal static string PartName(string recordingId, int part) =>
		string.Create(CultureInfo.InvariantCulture, $"{recordingId}-{part:D4}{SshRecordingFormat.FILE_EXTENSION}");

	private static bool TryParseName(string name, out string recordingId, out int part)
	{
		recordingId = string.Empty;
		part = 0;

		if (!name.EndsWith(SshRecordingFormat.FILE_EXTENSION, StringComparison.Ordinal))
		{
			return false;
		}

		string stem = name[..^SshRecordingFormat.FILE_EXTENSION.Length];
		int dash = stem.LastIndexOf('-');

		if (dash <= 0 || !int.TryParse(stem.AsSpan(dash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out part))
		{
			return false;
		}

		recordingId = stem[..dash];

		return true;
	}
}
