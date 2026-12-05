// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>One line of an order.</summary>
/// <param name="Sku">The article.</param>
/// <param name="Quantity">How many of it.</param>
internal sealed record OrderLine(string Sku, int Quantity);

/// <summary>The lines of one order, as the warehouse gets them.</summary>
/// <param name="OrderId">The order.</param>
/// <param name="Lines">What it asks for.</param>
internal sealed record PickList(string OrderId, IReadOnlyList<OrderLine> Lines);

/// <summary>The warehouse.</summary>
internal interface IInventorySteps
{
	/// <summary>Takes the lines of an order off the shelves.</summary>
	/// <param name="pickList">What to pick.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the number of articles picked.</returns>
	[Step(Name = "Inventory.PickItems", Version = "V1")]
	Task<int> PickItemsAsync(PickList pickList, CancellationToken cancellationToken = default);

	/// <summary>Puts picked lines back, when an order is cancelled.</summary>
	/// <param name="pickList">What to put back.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the number of articles put back.</returns>
	[Step(Name = "Inventory.ReturnItems", Version = "V1")]
	Task<int> ReturnItemsAsync(PickList pickList, CancellationToken cancellationToken = default);
}

/// <summary>A warehouse that only writes down what it was asked.</summary>
/// <param name="logger">Where it writes.</param>
internal sealed class InventorySteps(ILogger<InventorySteps> logger) : IInventorySteps
{
	/// <inheritdoc/>
	public Task<int> PickItemsAsync(PickList pickList, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(pickList);

		DemoLog.FakeCall(logger, "warehouse picked", pickList.OrderId);
		return Task.FromResult(pickList.Lines.Sum(static line => line.Quantity));
	}

	/// <inheritdoc/>
	public Task<int> ReturnItemsAsync(PickList pickList, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(pickList);

		DemoLog.FakeCall(logger, "warehouse put back", pickList.OrderId);
		return Task.FromResult(pickList.Lines.Sum(static line => line.Quantity));
	}
}
