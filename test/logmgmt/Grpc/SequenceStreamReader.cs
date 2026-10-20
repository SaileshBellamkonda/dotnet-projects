// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// An <see cref="IAsyncStreamReader{T}"/> over a fixed sequence that can end either normally or by throwing, which
/// stands in for a client stream that completes or breaks part-way.
/// </summary>
/// <typeparam name="T">The message type of the stream.</typeparam>
/// <param name="items">The messages to deliver, in order.</param>
/// <param name="faultAfterItems">The exception thrown once <paramref name="items"/> is exhausted, or <see langword="null"/> to complete normally.</param>
internal sealed class SequenceStreamReader<T>(IEnumerable<T> items, Exception? faultAfterItems = null) : IAsyncStreamReader<T>
{
	private readonly IEnumerator<T> _enumerator = items.GetEnumerator();

	/// <inheritdoc/>
	public T Current => _enumerator.Current;

	/// <inheritdoc/>
	public Task<bool> MoveNext(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();
		if (_enumerator.MoveNext())
		{
			return Task.FromResult(true);
		}

		if (faultAfterItems is not null)
		{
			return Task.FromException<bool>(faultAfterItems);
		}

		return Task.FromResult(false);
	}
}
