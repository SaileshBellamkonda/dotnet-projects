// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <summary>Reads the bodies of requests from senders who are not verified yet, at a bounded cost.</summary>
/// <param name="limits">What the bodies not verified yet may cost together, and the time one has to arrive.</param>
/// <param name="timeProvider">The clock of that time.</param>
/// <remarks>
/// One instance has one budget. What arrives counts against it until the caller disposes what was read, which it does once
/// the request is judged: bytes are what costs, so a connection that sends nothing takes nothing from the others.
/// </remarks>
internal sealed class BoundedBodyReader(WebhookReadLimits limits, TimeProvider timeProvider)
{
	/// <summary>The body bytes that requests not judged yet hold right now.</summary>
	private long _unverifiedBytes;

	/// <summary>Reads the body of a request.</summary>
	/// <param name="request">The request.</param>
	/// <param name="maxBytes">The longest body this request may have.</param>
	/// <param name="unverified">Whether the sender is still to be verified, which puts the body under the budget and the time limit.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task completing with the body, or why it was not read. The caller disposes it.</returns>
	public async Task<BoundedBody> ReadAsync(HttpRequest request, int maxBytes, bool unverified, CancellationToken cancellationToken = default)
	{
		// A declared length is refused without reading; a chunked body is counted while it arrives.
		if (request.ContentLength > maxBytes)
		{
			return new BoundedBody(StatusCodes.Status413PayloadTooLarge);
		}

		using CancellationTokenSource deadline = new(unverified ? limits.Timeout : Timeout.InfiniteTimeSpan, timeProvider);
		using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
		long held = 0;
		bool handedOver = false;
		byte[] buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
		try
		{
			using MemoryStream collected = new();
			int read;
			while ((read = await request.Body.ReadAsync(buffer, reading.Token).ConfigureAwait(false)) > 0)
			{
				if (collected.Length + read > maxBytes)
				{
					return new BoundedBody(StatusCodes.Status413PayloadTooLarge);
				}

				if (unverified)
				{
					held += read;
					if (Interlocked.Add(ref _unverifiedBytes, read) > limits.MaxUnverifiedBytes)
					{
						return new BoundedBody(StatusCodes.Status503ServiceUnavailable);
					}
				}

				await collected.WriteAsync(buffer.AsMemory(0, read), reading.Token).ConfigureAwait(false);
			}

			BoundedBody body = new(null, collected.ToArray(), this, held);
			handedOver = true;
			return body;
		}
		catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return new BoundedBody(StatusCodes.Status408RequestTimeout);
		}
		finally
		{
			if (!handedOver)
			{
				Release(held);
			}

			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	/// <summary>Gives bytes back to the budget.</summary>
	/// <param name="bytes">The bytes.</param>
	internal void Release(long bytes) => _ = Interlocked.Add(ref _unverifiedBytes, -bytes);
}

/// <summary>A body that was read, or why it was not. Disposing it gives its bytes back to the budget of its reader.</summary>
internal sealed class BoundedBody : IDisposable
{
	private BoundedBodyReader? _reader;

	private readonly long _held;

	/// <summary>Initializes a new instance of the <see cref="BoundedBody"/> class.</summary>
	/// <param name="refusal">The status that refuses the request, or <see langword="null"/>.</param>
	/// <param name="bytes">The body.</param>
	/// <param name="reader">The reader whose budget holds the body.</param>
	/// <param name="held">The bytes it holds there.</param>
	public BoundedBody(int? refusal, byte[]? bytes = null, BoundedBodyReader? reader = null, long held = 0)
	{
		Refusal = refusal;
		Bytes = bytes ?? [];
		_reader = reader;
		_held = held;
	}

	/// <summary>Gets the status that refuses the request.</summary>
	/// <value><see langword="null"/> when the body was read.</value>
	public int? Refusal { get; }

	/// <summary>Gets the body.</summary>
	/// <value>Empty when the body was not read.</value>
	public byte[] Bytes { get; }

	/// <inheritdoc/>
	public void Dispose() => Interlocked.Exchange(ref _reader, null)?.Release(_held);
}
