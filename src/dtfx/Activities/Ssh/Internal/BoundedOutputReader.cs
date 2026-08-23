// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.DTFx.Activities.Ssh.Internal;

/// <summary>
/// Reads one output stream of a remote command to its end while keeping no more of it than the activity result may hold.
/// </summary>
internal static class BoundedOutputReader
{
	/// <summary>
	/// Reads <paramref name="stream"/> to its end on a thread of its own and returns the start of its text.
	/// </summary>
	/// <param name="stream">The stream to read; it is left open.</param>
	/// <param name="encoding">The encoding of the text.</param>
	/// <param name="maxLength">
	/// The largest number of characters to keep; zero or a negative value keeps everything. One character fewer is kept when the limit falls
	/// inside a surrogate pair.
	/// </param>
	/// <param name="discard"><see langword="true"/> to read the stream to its end and keep nothing.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the kept text, or <see langword="null"/> when there is none, and whether text was dropped for being past <paramref name="maxLength"/>.
	/// </returns>
	/// <remarks>
	/// The streams of SSH.NET block a read until the server sends more, which can take as long as the command runs, so the read does not occupy a thread pool thread.
	/// </remarks>
	public static Task<(string? Value, bool Truncated)> ReadAsync(Stream stream, Encoding encoding, int maxLength, bool discard)
		=> Task.Factory.StartNew(
			() => Read(stream, encoding, maxLength, discard),
			CancellationToken.None,
			TaskCreationOptions.LongRunning,
			TaskScheduler.Default);

	private static (string? Value, bool Truncated) Read(Stream stream, Encoding encoding, int maxLength, bool discard)
	{
		if (discard)
		{
			stream.CopyTo(Stream.Null);
			return (null, false);
		}

		using StreamReader reader = new(stream, encoding, detectEncodingFromByteOrderMarks: true, bufferSize: -1, leaveOpen: true);
		char[] buffer = new char[4096];
		StringBuilder kept = new();
		bool truncated = false;
		int read;
		while ((read = reader.Read(buffer, 0, buffer.Length)) > 0)
		{
			int take = maxLength > 0 ? Math.Min(read, maxLength - kept.Length) : read;
			kept.Append(buffer, 0, take);
			truncated |= take < read;
		}

		// Half of a surrogate pair is not valid text, so a cut that ends on its first half drops that half too.
		if (truncated && kept.Length > 0 && char.IsHighSurrogate(kept[^1]))
		{
			kept.Length--;
		}

		return (kept.Length == 0 ? null : kept.ToString(), truncated);
	}
}
