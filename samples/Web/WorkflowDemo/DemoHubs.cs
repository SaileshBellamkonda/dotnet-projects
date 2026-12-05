// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo;

/// <summary>
/// The task hubs of the online shop. A name is the hub's route segment, its name in the database and the key of its
/// store, client and worker.
/// </summary>
internal static class DemoHubs
{
	/// <summary>Orders, shipments, returns and the stock.</summary>
	public const string ORDERS = "orders";

	/// <summary>Support tickets and new customers.</summary>
	public const string SUPPORT = "support";

	/// <summary>The jobs that keep the shop's data in order.</summary>
	public const string PLATFORM = "platform";

	/// <summary>Gets every hub of the demo.</summary>
	public static IReadOnlyList<string> All { get; } = [ORDERS, SUPPORT, PLATFORM];
}
