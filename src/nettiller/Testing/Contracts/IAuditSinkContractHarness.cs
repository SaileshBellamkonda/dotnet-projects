// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What an implementation of <see cref="IAuditSink"/> supplies to <see cref="AuditSinkContractScenarios"/>: the sink and a way to read back what its store holds.
/// </summary>
/// <remarks>
/// <para>
/// The scenarios test the sink side of the seam only: what a sink does with the events it is given. What the client does with a sink that throws, is cancelled or is too slow (it is logged once and its event is dropped, and the
/// result of the operation does not change) belongs to the client, which has its own tests.
/// </para>
/// <para>
/// The harness is created for one scenario and disposed after it, so it can own a directory, a database or a connection of its own. A sink that queues what it is given and writes it later settles the queue inside
/// <see cref="ReadStoredAsync"/>, so that what the scenario read back is everything the sink accepted so far.
/// </para>
/// </remarks>
public interface IAuditSinkContractHarness : IAsyncDisposable
{
	/// <summary>Gets the optional behaviours of the sink.</summary>
	/// <value>The capabilities; they do not change during the life of the harness.</value>
	AuditSinkContractCapabilities Capabilities { get; }

	/// <summary>Gets the sink under test, as the package registers it.</summary>
	/// <value>The sink; it is shared by every call of the scenario, as the container shares it.</value>
	IAuditSink Sink { get; }

	/// <summary>Reads back what the store of <see cref="Sink"/> holds.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the stored events, in the order the store holds them, empty when the store holds none. The time and the duration of an event are kept at least to the millisecond; every
	/// other member comes back as it was written.
	/// </returns>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	ValueTask<IReadOnlyList<AuditEvent>> ReadStoredAsync(CancellationToken cancellationToken);
}
