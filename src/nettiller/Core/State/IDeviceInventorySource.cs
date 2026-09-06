// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.State;

/// <summary>
/// A list of the devices of a fleet that lives outside NetTiller: a file, a configuration database, a cloud account.
/// </summary>
/// <remarks>
/// <para>
/// A source answers one question, which devices exist, and answers it as <see cref="DeviceInventoryEntry"/> values that convert to the <see cref="DeviceTarget"/> every client call takes. It carries no credentials: an entry names the
/// credential domain a device belongs to, and the host picks the keyed client of that domain. A plugin or a host registers its sources with <see cref="NetTillerStateBuilderExtensions.AddInventorySource{TSource}"/>, and a host reads
/// them, in registration order, from <see cref="InventorySourceRegistry"/>. NetTiller merges nothing: when a host wants one list from several sources, it enumerates them in the order it prefers.
/// </para>
/// <para>
/// A source is created by the container as a singleton, so it must be safe for concurrent calls. A listing is a snapshot taken when the enumeration starts. A source that cannot list reports it from the enumeration, with an
/// exception whose message names no device, no address and no path, because the text of an exception reaches logs; a source that reads an external system also never lets a credential into that message.
/// </para>
/// </remarks>
public interface IDeviceInventorySource
{
	/// <summary>Gets the name of the source.</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores, for example <c>file</c> or <c>cmdb</c>. Names are compared ignoring case; when two registered sources share a name, the one registered first is used.</value>
	string Name { get; }

	/// <summary>Lists the devices of the source.</summary>
	/// <param name="cancellationToken">A token to observe while listing.</param>
	/// <returns>The entries, in the order of the source. The <see cref="DeviceInventoryEntry.Name"/> of an entry is unique within one listing, ignoring case.</returns>
	/// <remarks>
	/// The listing starts when the enumeration starts, and a failure is thrown by the enumeration, not by this call. A source that cannot give a consistent list throws before the first entry, so a consumer never holds a
	/// partial inventory that looks complete. Cancellation is observed while the source waits and between entries.
	/// </remarks>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	IAsyncEnumerable<DeviceInventoryEntry> ListAsync(CancellationToken cancellationToken);
}
