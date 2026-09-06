// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// The entries a parser has read so far, in file order, with the rule that a name appears once.
/// </summary>
internal sealed class InventoryEntries
{
	private readonly List<DeviceInventoryEntry> _entries = [];

	private readonly HashSet<string> _names = new(StringComparer.OrdinalIgnoreCase);

	/// <summary>Gets the entries read so far.</summary>
	/// <value>The entries, in file order.</value>
	internal List<DeviceInventoryEntry> Entries => _entries;

	/// <summary>Adds an entry.</summary>
	/// <param name="entry">The entry.</param>
	/// <exception cref="InvalidDataException">An entry of the same name, ignoring case, was added before; the message is fixed text.</exception>
	internal void Add(DeviceInventoryEntry entry)
	{
		if (!_names.Add(entry.Name))
		{
			throw new InvalidDataException(FileDeviceInventorySource.DUPLICATE_NAME_MESSAGE);
		}

		_entries.Add(entry);
	}
}
