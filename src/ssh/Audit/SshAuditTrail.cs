// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Audit;

/// <summary>
/// Chains audit events and hands them to every sink through a queue of its own.
/// </summary>
/// <remarks>
/// <para>
/// With <see cref="SshAuditBuilderExtensions.AddAuditTrail"/> the events of a client or a server go through the trail of
/// its container to the sinks registered there. Every sink gets the same events in the same order, at its own pace: a
/// slow one delays neither the others nor the connection.
/// </para>
/// <para>
/// An event a sink cannot take, because it failed or is <see cref="SshAuditOptions.QueueCapacity"/> events behind, is
/// lost for that sink and counted. Once a sink can take events again, it is given one of type
/// <see cref="SshAuditEventTypes.EVENTS_LOST"/> whose property <c>count</c> says how many it lost.
/// </para>
/// <para>
/// Disposing cancels the writes in progress; events not yet taken are lost.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshAuditTrail : IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshAuditTrail"/> class.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="sinks">The sinks, which the trail does not dispose.</param>
	/// <exception cref="ArgumentNullException">Thrown when an argument is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when the settings leave out a kind of event that is always recorded.</exception>
	public SshAuditTrail(SshAuditOptions options, IEnumerable<ISshAuditSink> sinks) => throw new NotImplementedException();

	/// <summary>Gets how many events sinks did not get, over all of them.</summary>
	/// <value>It only rises.</value>
	public long LostEvents => throw new NotImplementedException();

	/// <summary>Gets how far the slowest sink is behind.</summary>
	/// <value>The events it was handed and has not yet taken.</value>
	public int PendingEvents => throw new NotImplementedException();

	/// <summary>Gets the newest point of the chain, which a host keeps to check the chain and to go on from it.</summary>
	/// <value><see langword="null"/> before the first event of a new chain.</value>
	public SshAuditChainHead? Head => throw new NotImplementedException();

	/// <summary>Records an event, of the libraries, a plug-in or the application.</summary>
	/// <param name="auditEvent">The event. The trail gives it its sequence number.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns <see langword="false"/> when the operation the event belongs to is
	/// to be refused, because a sink cannot take it and the policy is <see cref="SshAuditFailurePolicy.Refuse"/>.
	/// </returns>
	public ValueTask<bool> RecordAsync(SshAuditEvent auditEvent, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
