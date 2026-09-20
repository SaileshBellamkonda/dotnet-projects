// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IDeviceInventorySource"/> supplies to <see cref="DeviceInventorySourceContractScenarios"/>: the source, the entries it lists, and, when it can, a source that cannot list.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the source side of the seam only: what a source lists and how it ends a listing. What a host does with several sources (it enumerates them in the order it prefers, and NetTiller merges nothing) belongs to
/// <see cref="InventorySourceRegistry"/>, which has its own tests.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a directory or a connection of its own.
/// </para>
/// </remarks>
public interface IDeviceInventorySourceContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the source.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	DeviceInventorySourceContractCapabilities Capabilities { get; }

	/// <summary>Gets the source under test, as the package registers it.</summary>
	/// <value>The source; it is shared by every call of the scenario, as the container shares it.</value>
	IDeviceInventorySource Source { get; }

	/// <summary>Gets the entries the source lists, in the order of the source.</summary>
	/// <value>At least one entry; the name of an entry differs from the others ignoring case, and every entry converts to a <see cref="DeviceTarget"/>. The source lists exactly these entries every time it is asked.</value>
	IReadOnlyList<DeviceInventoryEntry> Entries { get; }

	/// <summary>Gets texts that the message of a failure of the source must not hold.</summary>
	/// <value>The names and addresses of the devices of the source and the path or the address of what it reads, as texts of three characters or more that the fixed text of an error does not contain by chance.</value>
	IReadOnlyList<string> Sensitive { get; }

	/// <summary>Creates a source of the same implementation that cannot list.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the source; the harness disposes whatever it created for it. It is only called when <see cref="DeviceInventorySourceContractCapabilities.CanFail"/> is <see langword="true"/>.</returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<IDeviceInventorySource> CreateSourceThatCannotListAsync(CancellationToken cancellationToken);
}
