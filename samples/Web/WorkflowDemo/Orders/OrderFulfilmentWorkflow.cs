// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>An order to fulfil.</summary>
internal sealed record OrderInput : BaseInput
{
	/// <summary>Gets the order. An id ending in <c>-retry</c> has a payment that fails once; one ending in <c>-fail</c> cannot be shipped.</summary>
	public required string OrderId { get; init; }

	/// <summary>Gets what the customer pays.</summary>
	public decimal Amount { get; init; } = 40;

	/// <summary>Gets the lines of the order; each is shipped in its own parcel.</summary>
	public IReadOnlyList<OrderLine> Lines { get; init; } = [new("book", 1)];

	/// <summary>Gets how long each parcel waits for the carrier.</summary>
	public int PickupTimeoutSeconds { get; init; } = 3600;
}

/// <summary>How an order ended.</summary>
internal enum OrderOutcome
{
	/// <summary>Every parcel left.</summary>
	Shipped,

	/// <summary>It could not be finished, and what was done was undone.</summary>
	Cancelled,
}

/// <summary>What became of an order.</summary>
internal sealed record OrderResult : BaseResult
{
	/// <summary>Gets how it ended.</summary>
	public required OrderOutcome Outcome { get; init; }

	/// <summary>Gets the tracking numbers of the parcels that left.</summary>
	public IReadOnlyList<string> TrackingNumbers { get; init; } = [];

	/// <summary>Gets how many attempts the charge took, zero when it was never made.</summary>
	public int PaymentAttempts { get; init; }

	/// <summary>Gets why it was cancelled.</summary>
	public string? Reason { get; init; }
}

/// <summary>
/// An order from the warehouse to the customer. It shows a step that is retried with backoff, an idempotency key from
/// <see cref="WorkflowRunContext.NewGuid"/> beside a fingerprint from <c>HashAsync</c> that the confirmation carries,
/// one sub-workflow for each parcel run side by side, and compensation: when a later part cannot be done, the earlier
/// ones are undone. The payment steps run under a named limit that all orders share.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class OrderFulfilmentWorkflow : WorkflowBase<OrderInput, OrderResult>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "OrderFulfilment";

	/// <summary>The name of the call that computes the order fingerprint.</summary>
	public const string FINGERPRINT_CALL = "order-fingerprint";

	private string _stage = "picking";

	/// <inheritdoc/>
	protected override async Task<OrderResult> ExecuteAsync(WorkflowRunContext context, OrderInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		IInventorySteps inventory = context.CreateClient<IInventorySteps>();
		IPaymentSteps payments = context.CreateClient<IPaymentSteps>(new StepCallOptions
		{
			Retry = new StepRetryPolicy(TimeSpan.FromSeconds(1), maxAttempts: 3) { BackoffCoefficient = 2 },
			Limit = new WorkflowStepLimit(OrdersHubRegistration.PAYMENTS_LIMIT),
		});
		PickList pickList = new(input.OrderId, input.Lines);

		await inventory.PickItemsAsync(pickList).ConfigureAwait(true);

		_stage = "charging";
		// Two values that are not interchangeable. The key names the charge: NewGuid gives the same one to every attempt,
		// replay and rewind, so the provider charges once. The fingerprint is a hash of the order for the confirmation to
		// quote. It is no key: HashAsync makes no promise of the same value when the call has to be made again.
		ChargeRequest charge = new(input.OrderId, input.Amount, context.NewGuid());
		string fingerprint = await context.HashAsync(FINGERPRINT_CALL, input).ConfigureAwait(true);
		PaymentReceipt receipt;
		try
		{
			receipt = (await payments.ChargeAsync(charge).ConfigureAwait(true))!;
		}
		catch (StepFailedException exception)
		{
			await inventory.ReturnItemsAsync(pickList).ConfigureAwait(true);
			return await CancelAsync(context, input, 0, exception.Message).ConfigureAwait(true);
		}

		_stage = "shipping";
		string reason;
		try
		{
			ShipmentResult[] parcels = await Task.WhenAll(input.Lines.Select(line => context.CreateSubWorkflow<ShipmentResult>(
				ShipmentWorkflow.NAME,
				"V1",
				instanceId: null,
				new ShipmentInput { OrderId = input.OrderId, Sku = line.Sku, PickupTimeoutSeconds = input.PickupTimeoutSeconds }))).ConfigureAwait(true);

			if (parcels.All(static parcel => parcel.PickedUp))
			{
				_stage = "shipped";
				await context.CreateClient<INotificationSteps>()
					.NotifyCustomerAsync(new CustomerNotice(input.OrderId, "Your order is on its way.", fingerprint))
					.ConfigureAwait(true);

				return new OrderResult
				{
					Outcome = OrderOutcome.Shipped,
					TrackingNumbers = [.. parcels.Select(static parcel => parcel.TrackingNumber)],
					PaymentAttempts = receipt.Attempts,
				};
			}

			reason = "No carrier took a parcel in time.";
		}
		catch (SubWorkflowFailedException exception)
		{
			reason = exception.Message;
		}

		// Undone in the reverse order of doing it.
		_stage = "compensating";
		await payments.RefundAsync(new RefundRequest(input.OrderId, input.Amount)).ConfigureAwait(true);
		await inventory.ReturnItemsAsync(pickList).ConfigureAwait(true);

		return await CancelAsync(context, input, receipt.Attempts, reason).ConfigureAwait(true);
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => _stage;

	private async Task<OrderResult> CancelAsync(WorkflowRunContext context, OrderInput input, int paymentAttempts, string reason)
	{
		await context.CreateClient<INotificationSteps>()
			.NotifyCustomerAsync(new CustomerNotice(input.OrderId, "Your order was cancelled."))
			.ConfigureAwait(true);
		_stage = "cancelled";

		return new OrderResult { Outcome = OrderOutcome.Cancelled, PaymentAttempts = paymentAttempts, Reason = reason };
	}
}
