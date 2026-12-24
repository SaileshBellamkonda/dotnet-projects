// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.NetBox;

/// <summary>
/// Extension methods on the state scope that register the NetBox inventory source.
/// </summary>
public static class NetBoxInventoryBuilderExtensions
{
	/// <summary>Registers the inventory source of one NetBox server.</summary>
	/// <param name="builder">The state scope builder.</param>
	/// <param name="configure">Sets the options of the server.</param>
	/// <returns>The same <paramref name="builder"/>, for chaining.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="builder"/> or <paramref name="configure"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The verb was called before.</exception>
	/// <remarks>The options are checked when the host starts. <c>RemoveInventorySource&lt;NetBoxInventorySource&gt;</c> takes the source away. A second server is added as an instance with <c>AddInventorySource</c>.</remarks>
	public static IStateBuilder AddNetBoxInventorySource(this IStateBuilder builder, Action<NetBoxInventoryOptions> configure) => throw new NotImplementedException();
}
