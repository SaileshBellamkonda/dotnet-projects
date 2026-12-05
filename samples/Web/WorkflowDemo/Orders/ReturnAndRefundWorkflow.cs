// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>Goods a customer sends back.</summary>
internal sealed record ReturnInput : BaseInput
{
	/// <summary>Gets the order they came with.</summary>
	public required string OrderId { get; init; }

	/// <summary>Gets the article.</summary>
	public string Sku { get; init; } = "book";

	/// <summary>Gets how many of it.</summary>
	public int Quantity { get; init; } = 1;

	/// <summary>Gets what is to be refunded. Above <see cref="ReturnAndRefundWorkflow.APPROVAL_LIMIT"/> somebody approves it first.</summary>
	public decimal Amount { get; init; } = 40;

	/// <summary>Gets how long the approval stays open.</summary>
	public int ApprovalTimeoutSeconds { get; init; } = 86_400;

	/// <summary>Gets how long the shop waits for the parcel.</summary>
	public int ParcelTimeoutSeconds { get; init; } = 86_400;
}

/// <summary>How a return ended.</summary>
internal enum ReturnOutcome
{
	/// <summary>The goods are back in stock and the money is back with the customer.</summary>
	Refunded,

	/// <summary>The approver said no.</summary>
	Denied,

	/// <summary>Nobody decided in time.</summary>
	ApprovalTimedOut,

	/// <summary>The parcel never arrived.</summary>
	NeverReceived,
}

/// <summary>What became of a return.</summary>
internal sealed record ReturnDecision : BaseResult
{
	/// <summary>Gets how it ended.</summary>
	public required ReturnOutcome Outcome { get; init; }

	/// <summary>Gets the approver's reason.</summary>
	public string? Reason { get; init; }

	/// <summary>Gets the stock of the article before the goods were put back.</summary>
	/// <value>Read under the same lock as the change, so nothing came between the two.</value>
	public int? StockBefore { get; init; }

	/// <summary>Gets the stock of the article after the goods were put back.</summary>
	public int? StockOnHand { get; init; }
}

/// <summary>The data of the event <c>ReturnReceived</c>.</summary>
/// <param name="Note">What the warehouse noticed.</param>
internal sealed record ParcelReceipt(string? Note);

/// <summary>
/// A return and its refund. It shows an approval above a limit, with its timeout, an event the warehouse raises when
/// the parcel arrives, and an entity called under a lock.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class ReturnAndRefundWorkflow : WorkflowBase<ReturnInput, ReturnDecision>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "ReturnAndRefund";

	/// <summary>The event that says the parcel arrived.</summary>
	public const string RECEIVED_EVENT = "ReturnReceived";

	/// <summary>The largest refund that needs no approval.</summary>
	public const int APPROVAL_LIMIT = 100;

	private string _stage = "checking";

	/// <inheritdoc/>
	protected override async Task<ReturnDecision> ExecuteAsync(WorkflowRunContext context, ReturnInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		if (input.Amount > APPROVAL_LIMIT)
		{
			_stage = "waiting for approval";
			ApprovalResult approval = await context.RequestApproval(
				DemoApprovalAuthorizer.RETURNS_GROUP,
				FormattableString.Invariant($"Refund {input.Amount} for the return of order {input.OrderId}"),
				TimeSpan.FromSeconds(input.ApprovalTimeoutSeconds)).ConfigureAwait(true);

			if (approval.Decision != ApprovalDecision.Approve)
			{
				_stage = "refused";
				return new ReturnDecision
				{
					Outcome = approval.Decision == ApprovalDecision.TimeOut ? ReturnOutcome.ApprovalTimedOut : ReturnOutcome.Denied,
					Reason = approval.Reason,
				};
			}
		}

		_stage = $"waiting for the event {RECEIVED_EVENT}";
		try
		{
			await context.ReceiveEvent<ParcelReceipt?>(RECEIVED_EVENT, TimeSpan.FromSeconds(input.ParcelTimeoutSeconds)).ConfigureAwait(true);
		}
		catch (EventReceiveTimeoutException)
		{
			_stage = "no parcel";
			return new ReturnDecision { Outcome = ReturnOutcome.NeverReceived };
		}

		_stage = "refunding";
		await context.CreateClient<IPaymentSteps>().RefundAsync(new RefundRequest(input.OrderId, input.Amount)).ConfigureAwait(true);

		int before;
		int onHand;
		IAsyncDisposable stockLock = await context.LockEntitiesAsync((InventoryEntity.NAME, input.Sku)).ConfigureAwait(true);
		await using (stockLock.ConfigureAwait(true))
		{
			before = await context.CallEntityAsync<int>(InventoryEntity.NAME, input.Sku, InventoryEntity.GET).ConfigureAwait(true);
			onHand = await context.CallEntityAsync<int>(InventoryEntity.NAME, input.Sku, InventoryEntity.RESTOCK, new StockChange(input.Quantity)).ConfigureAwait(true);
		}

		await context.CreateClient<INotificationSteps>()
			.NotifyCustomerAsync(new CustomerNotice(input.OrderId, "Your refund is on its way."))
			.ConfigureAwait(true);
		_stage = "refunded";

		return new ReturnDecision { Outcome = ReturnOutcome.Refunded, StockBefore = before, StockOnHand = onHand };
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => _stage;
}
