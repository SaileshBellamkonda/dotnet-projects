// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>A parcel to send.</summary>
/// <param name="OrderId">The order. An id ending in <c>-fail</c> cannot be shipped.</param>
/// <param name="Sku">The article in the parcel.</param>
internal sealed record LabelRequest(string OrderId, string Sku);

/// <summary>The carrier.</summary>
internal interface IShippingSteps
{
	/// <summary>Books a parcel with the carrier.</summary>
	/// <param name="request">The parcel.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the tracking number.</returns>
	[Step(Name = "Shipping.CreateLabel", Version = "V1")]
	Task<string> CreateLabelAsync(LabelRequest request, CancellationToken cancellationToken = default);

	/// <summary>Cancels a booking.</summary>
	/// <param name="trackingNumber">The booking.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the tracking number that was cancelled.</returns>
	[Step(Name = "Shipping.CancelLabel", Version = "V1")]
	Task<string> CancelLabelAsync(string trackingNumber, CancellationToken cancellationToken = default);
}

/// <summary>A carrier that only writes down what it was asked.</summary>
/// <param name="logger">Where it writes.</param>
internal sealed class ShippingSteps(ILogger<ShippingSteps> logger) : IShippingSteps
{
	/// <inheritdoc/>
	public Task<string> CreateLabelAsync(LabelRequest request, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(request);

		if (request.OrderId.EndsWith("-fail", StringComparison.Ordinal))
		{
			throw new InvalidOperationException($"No carrier delivers to the address of order {request.OrderId}.");
		}

		DemoLog.FakeCall(logger, "parcel booked", request.OrderId);
		return Task.FromResult($"TRK-{request.OrderId}-{request.Sku}");
	}

	/// <inheritdoc/>
	public Task<string> CancelLabelAsync(string trackingNumber, CancellationToken cancellationToken = default)
	{
		DemoLog.FakeCall(logger, "parcel cancelled", trackingNumber);
		return Task.FromResult(trackingNumber);
	}
}
