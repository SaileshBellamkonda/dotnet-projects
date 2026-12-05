// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>A charge to make.</summary>
/// <param name="OrderId">The order. An id ending in <c>-retry</c> makes the first attempt fail.</param>
/// <param name="Amount">How much.</param>
/// <param name="IdempotencyKey">The same for every attempt of one charge, so that the provider charges once.</param>
internal sealed record ChargeRequest(string OrderId, decimal Amount, Guid IdempotencyKey);

/// <summary>A charge or a refund that was made.</summary>
/// <param name="PaymentId">The provider's id of it.</param>
/// <param name="Attempts">How many attempts it took.</param>
internal sealed record PaymentReceipt(string PaymentId, int Attempts);

/// <summary>Money to give back.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="Amount">How much.</param>
internal sealed record RefundRequest(string OrderId, decimal Amount);

/// <summary>The payment provider.</summary>
internal interface IPaymentSteps
{
	/// <summary>Charges the customer.</summary>
	/// <param name="request">The charge.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the receipt.</returns>
	[Step(Name = "Payments.Charge", Version = "V1")]
	Task<PaymentReceipt> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken = default);

	/// <summary>Gives money back.</summary>
	/// <param name="request">The refund.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the receipt.</returns>
	[Step(Name = "Payments.Refund", Version = "V1")]
	Task<PaymentReceipt> RefundAsync(RefundRequest request, CancellationToken cancellationToken = default);
}

/// <summary>
/// A payment provider in memory. It remembers each idempotency key, which is what lets an attempt that is run again
/// charge nothing a second time.
/// </summary>
/// <param name="logger">Where it writes.</param>
internal sealed class PaymentSteps(ILogger<PaymentSteps> logger) : IPaymentSteps
{
	private readonly ConcurrentDictionary<Guid, int> _attempts = new();

	/// <inheritdoc/>
	public Task<PaymentReceipt> ChargeAsync(ChargeRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		int attempt = _attempts.AddOrUpdate(request.IdempotencyKey, 1, static (_, previous) => previous + 1);
		if (attempt == 1 && request.OrderId.EndsWith("-retry", StringComparison.Ordinal))
		{
			throw new TimeoutException("The payment provider did not answer in time. Try again.");
		}

		DemoLog.FakeCall(logger, "customer charged", request.OrderId);
		return Task.FromResult(new PaymentReceipt($"pay-{request.IdempotencyKey:N}", attempt));
	}

	/// <inheritdoc/>
	public Task<PaymentReceipt> RefundAsync(RefundRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		DemoLog.FakeCall(logger, "customer refunded", request.OrderId);
		return Task.FromResult(new PaymentReceipt($"refund-{request.OrderId}", 1));
	}
}
