// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// The interactive shell of a <see cref="RawSshClient"/>.
/// </summary>
/// <param name="stream">The stream of the shell.</param>
internal sealed class RawSshShell(Stream stream)
{
	private readonly StringBuilder _received = new();

	private int _consumed;

	/// <summary>Writes text to the shell.</summary>
	/// <param name="text">The text.</param>
	/// <param name="cancellationToken">A token that abandons the write.</param>
	/// <returns>A task that completes when the text is on its way.</returns>
	internal async Task WriteAsync(string text, CancellationToken cancellationToken)
	{
		await stream.WriteAsync(Encoding.UTF8.GetBytes(text), cancellationToken).ConfigureAwait(false);
		await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Reads until the output that was not expected before holds a text.</summary>
	/// <param name="marker">The text.</param>
	/// <param name="limit">The longest time to wait.</param>
	/// <param name="cancellationToken">A token that abandons the wait.</param>
	/// <returns>The output up to the end of the text, or <see langword="null"/> when the channel ended or the time elapsed first.</returns>
	internal async Task<string?> ExpectAsync(string marker, TimeSpan limit, CancellationToken cancellationToken)
	{
		using CancellationTokenSource bounded = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		bounded.CancelAfter(limit);
		byte[] buffer = new byte[4096];
		try
		{
			while (true)
			{
				string pending = _received.ToString(_consumed, _received.Length - _consumed);
				int at = pending.IndexOf(marker, StringComparison.Ordinal);
				if (at >= 0)
				{
					_consumed += at + marker.Length;
					return pending[..(at + marker.Length)];
				}

				int read = await stream.ReadAsync(buffer, bounded.Token).ConfigureAwait(false);
				if (read <= 0)
				{
					return null;
				}

				_ = _received.Append(Encoding.UTF8.GetString(buffer, 0, read));
			}
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			return null;
		}
	}
}
