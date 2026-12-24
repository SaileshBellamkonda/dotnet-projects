// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Store.Internal;

/// <summary>
/// The data of every task hub of the in-memory stores of one service provider, and the one lock that guards it.
/// </summary>
/// <remarks>
/// An operation holds <see cref="Gate"/> from its first read to its last write, which is what a transaction is to a
/// database store. Nothing of <see cref="InMemoryHub"/> may be read or written without it.
/// </remarks>
internal sealed class InMemoryWorkflowDatabase
{
	private readonly Dictionary<string, InMemoryHub> _hubs = new(StringComparer.Ordinal);

	/// <summary>Gets the lock that guards every hub.</summary>
	internal Lock Gate { get; } = new();

	/// <summary>Gets the data of a hub, creating an empty one for a name that has none. The caller holds <see cref="Gate"/>.</summary>
	/// <param name="name">The name of the hub.</param>
	/// <returns>The data of the hub.</returns>
	internal InMemoryHub GetHub(string name)
	{
		if (!_hubs.TryGetValue(name, out InMemoryHub? hub))
		{
			hub = new InMemoryHub();
			_hubs.Add(name, hub);
		}

		return hub;
	}

	/// <summary>Removes a hub and everything it holds. The caller holds <see cref="Gate"/>.</summary>
	/// <param name="name">The name of the hub.</param>
	internal void RemoveHub(string name) => _hubs.Remove(name);
}
