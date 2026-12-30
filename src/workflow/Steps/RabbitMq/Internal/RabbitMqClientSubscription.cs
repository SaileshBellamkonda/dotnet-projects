// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using RabbitMQ.Client;

namespace GoldBull.Workflow.Steps.RabbitMq.Internal;

/// <summary>A consumption on a channel of the RabbitMQ client.</summary>
/// <param name="channel">The channel of the consumption, which this owns.</param>
/// <remarks>Deliveries are handled concurrently, so what settles them takes turns on the channel.</remarks>
internal sealed class RabbitMqClientSubscription(IChannel channel) : IRabbitMqSubscription
{
	private readonly SemaphoreSlim _turn = new(1, 1);
	private readonly TaskCompletionSource<string> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <inheritdoc/>
	public Task<string> Closed => _closed.Task;

	/// <summary>Records that the broker delivers no more; the first call says why.</summary>
	/// <param name="reason">What the broker or the client said.</param>
	public void Close(string reason) => _ = _closed.TrySetResult(reason);

	/// <inheritdoc/>
	public Task AcknowledgeAsync(ulong deliveryTag, CancellationToken cancellationToken)
		=> InTurnAsync(token => channel.BasicAckAsync(deliveryTag, multiple: false, token), cancellationToken);

	/// <inheritdoc/>
	public Task RejectAsync(ulong deliveryTag, CancellationToken cancellationToken)
		=> InTurnAsync(token => channel.BasicRejectAsync(deliveryTag, requeue: false, token), cancellationToken);

	/// <inheritdoc/>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A channel that is given up may fail to close.")]
	[SuppressMessage("Roslynator", "RCS1075:Avoid empty catch clause that catches System.Exception", Justification = "A channel that is given up may fail to close.")]
	public async ValueTask DisposeAsync()
	{
		try
		{
			// The broker requeues what is unsettled.
			await channel.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception)
		{
			// Nothing is left to do with it.
		}

		_turn.Dispose();
	}

	private async Task InTurnAsync(Func<CancellationToken, ValueTask> settle, CancellationToken cancellationToken)
	{
		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
		try
		{
			await settle(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _turn.Release();
		}
	}
}
