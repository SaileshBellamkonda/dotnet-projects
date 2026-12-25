// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Inventory.Lifecycle;

/// <summary>
/// A source of the end-of-sale and end-of-support dates of hardware models: a file, a plugin of an inventory server, a feed of a manufacturer.
/// </summary>
/// <remarks>
/// <para>
/// A plugin or a host registers its sources with <see cref="LifecycleSourceBuilderExtensions.AddLifecycleSource{TSource}"/>. A source is created by the container as a singleton, so it must be safe for concurrent calls.
/// </para>
/// <para>
/// A source that can skip a broken row implements <see cref="IDetailedDeviceLifecycleSource"/> as well, so that the row is listed in a report instead of disappearing.
/// </para>
/// <para>
/// The rules are those of the inventory seam (<see cref="IDeviceInventorySource"/>). A listing is a snapshot taken when the enumeration starts. A source that cannot give a consistent list reports it from the
/// enumeration, before the first record, so a consumer never holds part of the data that looks complete. The message of that exception is fixed text: it names no device, no address, no path, no value and no
/// credential, because the text of an exception reaches logs.
/// </para>
/// </remarks>
public interface IDeviceLifecycleSource
{
	/// <summary>Gets the name of the source.</summary>
	/// <value>One to 64 letters, digits, dots, hyphens and underscores, for example <c>file</c>. Names are compared ignoring case.</value>
	string Name { get; }

	/// <summary>Lists the records of the source.</summary>
	/// <param name="cancellationToken">A token to observe while listing.</param>
	/// <returns>The records, in the order of the source.</returns>
	/// <remarks>The listing starts when the enumeration starts, and a failure is thrown by the enumeration, not by this call. Cancellation is observed while the source waits and between records.</remarks>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	IAsyncEnumerable<DeviceLifecycleRecord> ListAsync(CancellationToken cancellationToken);
}
