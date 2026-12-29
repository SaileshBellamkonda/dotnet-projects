// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;

namespace GoldBull.Ssh.TestKit.InMemory;

/// <summary>
/// One end of a connection that lives in memory: the carrier a client or a server under test runs on.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="CreatePair"/> gives the two ends. The faults of a direction are set on <see cref="Outgoing"/> or
/// <see cref="Incoming"/>; what is outgoing for one end is incoming for the other. The stream has no synchronous reads or
/// writes.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public sealed class InMemoryCarrier : ISshCarrier
{
	private readonly InMemoryCarrierStream _stream;

	private InMemoryCarrier(InMemoryLink incoming, InMemoryLink outgoing, EndPoint? localEndPoint, EndPoint? remoteEndPoint)
	{
		Incoming = incoming;
		Outgoing = outgoing;
		LocalEndPoint = localEndPoint;
		RemoteEndPoint = remoteEndPoint;
		_stream = new InMemoryCarrierStream(incoming, outgoing);
	}

	/// <summary>Gets the direction this end reads.</summary>
	/// <value>The link the other end writes to.</value>
	public InMemoryLink Incoming { get; }

	/// <summary>Gets the direction this end writes.</summary>
	/// <value>The link the other end reads.</value>
	public InMemoryLink Outgoing { get; }

	/// <inheritdoc/>
	public Stream Stream => _stream;

	/// <inheritdoc/>
	public EndPoint? RemoteEndPoint { get; }

	/// <inheritdoc/>
	public EndPoint? LocalEndPoint { get; }

	/// <summary>Creates the two ends of a connection.</summary>
	/// <param name="timeProvider">The clock of the delays; the system clock when <see langword="null"/>.</param>
	/// <param name="clientEndPoint">The address of the client end, or <see langword="null"/> when it has none.</param>
	/// <param name="serverEndPoint">The address of the server end, or <see langword="null"/> when it has none.</param>
	/// <returns>The client end and the server end.</returns>
	public static (InMemoryCarrier Client, InMemoryCarrier Server) CreatePair(TimeProvider? timeProvider = null, EndPoint? clientEndPoint = null, EndPoint? serverEndPoint = null)
	{
		InMemoryLink toServer = new(timeProvider ?? TimeProvider.System);
		InMemoryLink toClient = new(timeProvider ?? TimeProvider.System);

		return (new InMemoryCarrier(toClient, toServer, clientEndPoint, serverEndPoint), new InMemoryCarrier(toServer, toClient, serverEndPoint, clientEndPoint));
	}

	/// <inheritdoc/>
	public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default)
	{
		if (cancellationToken.IsCancellationRequested)
		{
			return ValueTask.FromCanceled(cancellationToken);
		}

		Outgoing.CompleteWriter();

		return ValueTask.CompletedTask;
	}

	/// <summary>Breaks both directions now, as a lost network does.</summary>
	public void Abort()
	{
		Incoming.Abort();
		Outgoing.Abort();
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _stream.DisposeAsync();
}
