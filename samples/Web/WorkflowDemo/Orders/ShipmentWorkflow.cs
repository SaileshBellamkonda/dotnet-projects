// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>One parcel of an order.</summary>
internal sealed record ShipmentInput : BaseInput
{
	/// <summary>Gets the order.</summary>
	public required string OrderId { get; init; }

	/// <summary>Gets the article in the parcel.</summary>
	public required string Sku { get; init; }

	/// <summary>Gets how long the parcel waits for the carrier.</summary>
	public int PickupTimeoutSeconds { get; init; } = 3600;
}

/// <summary>What became of a parcel.</summary>
internal sealed record ShipmentResult : BaseResult
{
	/// <summary>Gets the tracking number.</summary>
	public required string TrackingNumber { get; init; }

	/// <summary>Gets whether the carrier took the parcel in time; its booking is cancelled otherwise.</summary>
	public required bool PickedUp { get; init; }
}

/// <summary>What a carrier says when it takes a parcel: the data of the event <c>CarrierPickedUp</c>.</summary>
/// <param name="Carrier">Who took it.</param>
internal sealed record CarrierPickup(string? Carrier);

/// <summary>
/// Ships one parcel: books it, then waits for the carrier's signal, and cancels the booking when none comes in time.
/// <see cref="OrderFulfilmentWorkflow"/> runs one for each line of an order, hidden from the list of instances as a
/// sub-workflow is unless it asks otherwise.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the workflow dispatcher via reflection.")]
[Workflow(Name = NAME, Version = "V1")]
internal sealed class ShipmentWorkflow : WorkflowBase<ShipmentInput, ShipmentResult>
{
	/// <summary>The workflow's name.</summary>
	public const string NAME = "Shipment";

	/// <summary>The event that says the carrier took the parcel.</summary>
	public const string PICKED_UP_EVENT = "CarrierPickedUp";

	private string _stage = "booking";

	/// <inheritdoc/>
	protected override async Task<ShipmentResult> ExecuteAsync(WorkflowRunContext context, ShipmentInput input)
	{
		ArgumentNullException.ThrowIfNull(context);
		ArgumentNullException.ThrowIfNull(input);

		IShippingSteps shipping = context.CreateClient<IShippingSteps>();
		string trackingNumber = await shipping.CreateLabelAsync(new LabelRequest(input.OrderId, input.Sku)).ConfigureAwait(true);

		_stage = $"waiting for the event {PICKED_UP_EVENT}";
		try
		{
			await context.ReceiveEvent<CarrierPickup?>(PICKED_UP_EVENT, TimeSpan.FromSeconds(input.PickupTimeoutSeconds)).ConfigureAwait(true);
		}
		catch (EventReceiveTimeoutException)
		{
			_stage = "no carrier came";
			await shipping.CancelLabelAsync(trackingNumber).ConfigureAwait(true);
			return new ShipmentResult { TrackingNumber = trackingNumber, PickedUp = false };
		}

		_stage = "picked up";
		return new ShipmentResult { TrackingNumber = trackingNumber, PickedUp = true };
	}

	/// <inheritdoc/>
	protected override object? OnGetStatus() => _stage;
}
