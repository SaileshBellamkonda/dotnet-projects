// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using Microsoft.AspNetCore.Http;

namespace GoldBull.Workflow.Api.Webhooks;

/// <content>Reading a body, and for a signed hook verifying it, at a bounded cost.</content>
internal sealed partial class WebhookReceiver
{
	/// <summary>The body bytes that deliveries not verified yet hold right now.</summary>
	private long _unverifiedBytes;

	/// <summary>Reads the body up to the limit of the hook and, where the signature covers it, verifies the delivery.</summary>
	/// <remarks>
	/// A token hook was verified from its headers already. For the others, what arrives counts against one budget for all such
	/// deliveries until this one is judged, and has to arrive in time: bytes are what costs, so a connection that sends nothing
	/// takes nothing from the others.
	/// </remarks>
	private async Task<Received> ReceiveBodyAsync(HttpRequest http, WebhookHook hook, WorkflowWebhookRequest request, CancellationToken cancellationToken)
	{
		// A declared length is refused without reading; a chunked body is counted while it arrives.
		int limit = hook.Options.MaxBodyBytes;
		if (http.ContentLength > limit)
		{
			return new Received(StatusCodes.Status413PayloadTooLarge);
		}

		bool unverified = !hook.Scheme.VerifiesHeadersOnly;
		using CancellationTokenSource deadline = new(unverified ? _limits.Timeout : Timeout.InfiniteTimeSpan, _timeProvider);
		using CancellationTokenSource reading = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, deadline.Token);
		long held = 0;
		byte[] buffer = ArrayPool<byte>.Shared.Rent(16 * 1024);
		try
		{
			using MemoryStream collected = new();
			int read;
			while ((read = await http.Body.ReadAsync(buffer, reading.Token).ConfigureAwait(false)) > 0)
			{
				if (collected.Length + read > limit)
				{
					return new Received(StatusCodes.Status413PayloadTooLarge);
				}

				if (unverified)
				{
					held += read;
					if (Interlocked.Add(ref _unverifiedBytes, read) > _limits.MaxUnverifiedBytes)
					{
						return new Received(StatusCodes.Status503ServiceUnavailable);
					}
				}

				await collected.WriteAsync(buffer.AsMemory(0, read), reading.Token).ConfigureAwait(false);
			}

			byte[] body = collected.ToArray();
			if (!unverified)
			{
				return new Received(null, body, body);
			}

			WorkflowWebhookVerification verification = hook.Verify(request.WithBody(body));
			return verification.IsVerified
				? new Received(null, body, verification.DeliveryIdentity)
				: new Received(StatusCodes.Status401Unauthorized);
		}
		catch (OperationCanceledException) when (deadline.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return new Received(StatusCodes.Status408RequestTimeout);
		}
		finally
		{
			_ = Interlocked.Add(ref _unverifiedBytes, -held);
			ArrayPool<byte>.Shared.Return(buffer);
		}
	}

	/// <summary>A body that was read, or why it was not.</summary>
	/// <param name="Refusal">The status of a refused delivery, or <see langword="null"/>.</param>
	/// <param name="Body">The body.</param>
	/// <param name="Identity">What names the delivery.</param>
	private readonly record struct Received(int? Refusal, byte[]? Body = null, ReadOnlyMemory<byte> Identity = default);
}
