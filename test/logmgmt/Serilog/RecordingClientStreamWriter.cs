// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// An <see cref="IClientStreamWriter{T}"/> that records every message written to it and whether the stream was completed.
/// </summary>
/// <typeparam name="T">The message type of the stream.</typeparam>
internal sealed class RecordingClientStreamWriter<T> : IClientStreamWriter<T>
{
	/// <summary>Gets the messages written, in order.</summary>
	public List<T> Messages { get; } = [];

	/// <summary>Gets a value indicating whether <see cref="CompleteAsync"/> has been called.</summary>
	public bool IsCompleted { get; private set; }

	/// <inheritdoc/>
	public WriteOptions? WriteOptions { get; set; }

	/// <inheritdoc/>
	public Task WriteAsync(T message)
	{
		Messages.Add(message);
		return Task.CompletedTask;
	}

	/// <inheritdoc/>
	public Task CompleteAsync()
	{
		IsCompleted = true;
		return Task.CompletedTask;
	}
}
