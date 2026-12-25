// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Testing.Contracts;

/// <summary>An <see cref="ISshAuditSink"/> and a way to read back what it stored or sent.</summary>
/// <remarks>
/// <para>
/// Make one for each scenario and dispose it afterwards.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public interface ISshAuditSinkContractHarness : IAsyncDisposable
{
	/// <summary>Gets the sink that is checked.</summary>
	/// <value>One instance, shared by every write of the scenario.</value>
	ISshAuditSink Sink { get; }

	/// <summary>Reads what the sink stored or sent.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns one text for each stored record, in the order of the store. A
	/// record holds at least the user name and the target of its event.
	/// </returns>
	/// <remarks>
	/// A scenario calls it once, after its last write, so a sink that queues can be flushed or disposed here.
	/// </remarks>
	ValueTask<IReadOnlyList<string>> ReadStoredAsync(CancellationToken cancellationToken = default);
}
