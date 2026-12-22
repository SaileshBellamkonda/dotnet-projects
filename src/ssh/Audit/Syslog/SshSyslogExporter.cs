// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable CA1065 // The stub has no behaviour yet, so its properties throw.

namespace GoldBull.Ssh.Audit.Syslog;

/// <summary>
/// An audit sink that exports events to a syslog collector.
/// </summary>
/// <remarks>
/// <para>
/// A write queues the message and returns; a task of its own sends them in order and tries again after a failure,
/// <see cref="SshSyslogOptions.ReconnectDelay"/> apart. The <c>sequenceId</c> counts the messages of this exporter from
/// 1. When <see cref="SshSyslogOptions.QueueCapacity"/> messages wait, further ones are dropped and counted, and after
/// the waiting ones are sent an event of type <see cref="SshAuditEventTypes.EVENTS_LOST"/> with the property
/// <c>count</c> says how many.
/// </para>
/// <para>
/// Disposing sends what waits as far as the transport takes it at once and then disposes the transport.
/// </para>
/// <para>
/// Specification: RFC 5424 section 7.3.1.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
public sealed class SshSyslogExporter : ISshAuditSink, IAsyncDisposable
{
	/// <summary>The key of the sink <see cref="SshSyslogBuilderExtensions.AddSyslogExport"/> adds.</summary>
	public const string SINK_NAME = "syslog";

	/// <summary>Initializes a new instance of the <see cref="SshSyslogExporter"/> class with a built-in transport.</summary>
	/// <param name="options">The settings.</param>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogExporter(SshSyslogOptions options) => throw new NotImplementedException();

	/// <summary>Initializes a new instance of the <see cref="SshSyslogExporter"/> class with a transport.</summary>
	/// <param name="options">The settings.</param>
	/// <param name="transport">The transport, which the exporter disposes.</param>
	/// <exception cref="ArgumentException">Thrown when the settings cannot be used.</exception>
	public SshSyslogExporter(SshSyslogOptions options, ISshSyslogTransport transport) => throw new NotImplementedException();

	/// <summary>Gets how many events were not queued because the queue was full.</summary>
	/// <value>It only rises.</value>
	public long DroppedMessages => throw new NotImplementedException();

	/// <inheritdoc/>
	/// <exception cref="InvalidOperationException">Thrown when the queue is full; the event is counted as dropped.</exception>
	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
