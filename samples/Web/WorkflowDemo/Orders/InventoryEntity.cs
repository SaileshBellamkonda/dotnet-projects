// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo.Orders;

/// <summary>What the shop has of one article.</summary>
/// <param name="OnHand">How many are in stock.</param>
internal sealed record StockState(int OnHand);

/// <summary>The input of the operation <c>restock</c>, for example <c>{"quantity":5}</c>.</summary>
/// <param name="Quantity">How many came in.</param>
internal sealed record StockChange(int Quantity);

/// <summary>
/// The stock of one article, a durable entity with the article as its key. Its operations run one at a time; a workflow
/// that reads and then writes takes a lock on it, so that nothing comes between the two.
/// </summary>
[SuppressMessage("Performance", "CA1812", Justification = "Instantiated by the worker's registration.")]
internal sealed class InventoryEntity : EntityBase<StockState>
{
	/// <summary>The entity's name.</summary>
	public const string NAME = "Inventory";

	/// <summary>The operation that answers how many are in stock.</summary>
	public const string GET = "get";

	/// <summary>The operation that adds to the stock.</summary>
	public const string RESTOCK = "restock";

	/// <summary>What the shop starts with of every article.</summary>
	public const int OPENING_STOCK = 100;

	/// <inheritdoc/>
	protected override Task<object?> ExecuteOperationAsync(string operationName, string? input)
	{
		State ??= new StockState(OPENING_STOCK);

		switch (operationName)
		{
			case GET:
				break;
			case RESTOCK:
				int quantity = ReadInput<StockChange>(input)?.Quantity ?? 0;
				ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity, nameof(input));
				State = State with { OnHand = State.OnHand + quantity };
				break;
			default:
				throw new ArgumentException($"The inventory has no operation '{operationName}'.", nameof(operationName));
		}

		return Task.FromResult<object?>(State.OnHand);
	}
}
