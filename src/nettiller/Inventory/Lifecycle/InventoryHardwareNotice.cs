// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// What an inventory server says of one end-of-support notice, before it is checked. A source that reads a server gives one for each item of the collection, and
/// <see cref="InventoryHardwareNoticeMapper"/> turns them into records.
/// </summary>
public sealed record InventoryHardwareNotice
{
	/// <summary>Gets the id of the notice on the server.</summary>
	/// <value>The id, or <see langword="null"/> when none can be told.</value>
	public string? Id { get; init; }

	/// <summary>Gets a value indicating whether the item could not be read.</summary>
	/// <value><see langword="true"/> to skip the notice as unreadable, whatever else it holds.</value>
	public bool IsUnreadable { get; init; }

	/// <summary>Gets a value indicating whether the notice is about something other than a model of device, such as a module or a part.</summary>
	/// <value><see langword="true"/> to pass the notice over: it is neither a record nor a skipped row.</value>
	public bool IsOtherHardware { get; init; }

	/// <summary>Gets the hardware model that the notice is about.</summary>
	/// <value>The model, or <see langword="null"/> when the notice names none that is known.</value>
	public InventoryHardwareModel? HardwareModel { get; init; }

	/// <summary>Gets the date of the end of sale, as <c>yyyy-MM-dd</c>.</summary>
	/// <value>The text the server sent, or <see langword="null"/>.</value>
	public string? EndOfSale { get; init; }

	/// <summary>Gets the date of the end of software maintenance, as <c>yyyy-MM-dd</c>.</summary>
	/// <value>The text the server sent, or <see langword="null"/>.</value>
	public string? EndOfSoftwareMaintenance { get; init; }

	/// <summary>Gets the date of the end of security updates, as <c>yyyy-MM-dd</c>.</summary>
	/// <value>The text the server sent, or <see langword="null"/>.</value>
	public string? EndOfSecurityUpdates { get; init; }

	/// <summary>Gets the date of the end of support, as <c>yyyy-MM-dd</c>.</summary>
	/// <value>The text the server sent, or <see langword="null"/>.</value>
	public string? EndOfSupport { get; init; }

	/// <summary>Gets where the notice is documented, which becomes the reference of the record.</summary>
	/// <value>The text the server sent, or <see langword="null"/>.</value>
	public string? Documentation { get; init; }

	/// <summary>Reads one item of a notice collection, so that one that cannot be read is one unreadable notice and fails nothing else.</summary>
	/// <typeparam name="TItem">What the source reads of an item.</typeparam>
	/// <param name="item">The item as the server sent it.</param>
	/// <param name="itemType">How it is read.</param>
	/// <param name="id">The id of the item, or <see langword="null"/> when none can be told.</param>
	/// <param name="convert">Gives the notice of what was read.</param>
	/// <returns>The notice. An unreadable one has <paramref name="id"/> only.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="itemType"/> or <paramref name="convert"/> is <see langword="null"/>.</exception>
	public static InventoryHardwareNotice Read<TItem>(JsonElement item, JsonTypeInfo<TItem> itemType, string? id, Func<TItem, InventoryHardwareNotice> convert)
		where TItem : class
	{
		ArgumentNullException.ThrowIfNull(itemType);
		ArgumentNullException.ThrowIfNull(convert);

		TItem? read = null;
		try
		{
			read = item.Deserialize(itemType);
		}
		catch (Exception exception) when (exception is JsonException or InvalidOperationException)
		{
			// The notice is unreadable.
		}

		return read is null ? new InventoryHardwareNotice { Id = id, IsUnreadable = true } : convert(read);
	}
}
