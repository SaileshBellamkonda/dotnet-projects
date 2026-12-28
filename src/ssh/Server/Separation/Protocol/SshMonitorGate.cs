// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using System.Net;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Protocol;
using GoldBull.Ssh.Server.Authentication;

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>The one way requests of a network process reach the monitor.</summary>
/// <remarks>
/// <para>
/// A request that is unknown, too long, malformed, out of state or over its rate, and a channel that fails, closes the
/// connection, is audited, counts against the client's address with the attempt guard and ends the network process. No name of a user goes into that
/// count: the network process chose it.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
/// <param name="states">The state and the rates of the connection.</param>
/// <param name="audit">What takes the audit events, or <see langword="null"/> for none.</param>
/// <param name="guard">The attempt guard, or <see langword="null"/> for none.</param>
/// <param name="remoteEndPoint">The client's address as the monitor knows it.</param>
/// <param name="kill">Ends the network process.</param>
internal sealed class SshMonitorGate(
	SshMonitorStateMachine states,
	ISshAuditRecorder? audit,
	ISshAttemptGuard? guard,
	EndPoint? remoteEndPoint,
	Action kill)
{
	private const string ACTION = "monitor-violation";
	private const string METHOD = "monitor";

	// A token of the gate's own: what ends the network process must not cancel what records why.
	private static readonly TimeSpan RecordTime = TimeSpan.FromSeconds(30);

	private int _violated;

	/// <summary>Gets the violation that ended the connection, or <see cref="SshMonitorViolation.None"/>.</summary>
	public SshMonitorViolation Violation { get; private set; }

	/// <summary>Reads the next request and judges it.</summary>
	/// <param name="channel">The channel from the network process.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the request, or <see langword="null"/> when no further one is taken.</returns>
	/// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is cancelled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "However the channel fails, the connection ends the same way.")]
	public async ValueTask<SshMonitorMessage?> ReceiveAsync(Stream channel, CancellationToken cancellationToken = default)
	{
		if (Volatile.Read(ref _violated) != 0)
		{
			return null;
		}

		while (true)
		{
			SshMonitorMessage? message;

			try
			{
				message = await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.NetworkProcess, cancellationToken).ConfigureAwait(false);
			}
			catch (SshException)
			{
				await ViolateAsync(SshMonitorViolation.Malformed, type: null).ConfigureAwait(false);

				return null;
			}
			catch (Exception exception) when (exception is not OutOfMemoryException
				&& !(exception is OperationCanceledException && cancellationToken.IsCancellationRequested))
			{
				await ViolateAsync(SshMonitorViolation.ChannelFailed, type: null).ConfigureAwait(false);

				return null;
			}

			if (message is null)
			{
				return null;
			}

			SshMonitorViolation violation = states.Admit(message);

			if (violation == SshMonitorViolation.None)
			{
				return message;
			}

			message.Erase();

			if (violation != SshMonitorViolation.Abandoned)
			{
				await ViolateAsync(violation, message.Type).ConfigureAwait(false);

				return null;
			}
		}
	}

	/// <summary>Ends the connection for a request that is not taken: ends the network process, audits and counts it.</summary>
	/// <param name="violation">Why it is not taken.</param>
	/// <param name="type">The type of the request, or <see langword="null"/> when none could be read.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the operation; it does nothing for a connection the monitor gave up.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Each step is taken whatever the one before it throws.")]
	public async ValueTask ViolateAsync(SshMonitorViolation violation, SshMonitorMessageType? type)
	{
		// A process that was not told yet that the connection is over does nothing wrong.
		if (states.IsAbandoned)
		{
			return;
		}

		// A channel that fails after the process said it disconnects is how that process ends, and no attempt of a client.
		bool ending = violation == SshMonitorViolation.ChannelFailed && states.State == SshMonitorState.Closing;
		states.End();

		if (Interlocked.Exchange(ref _violated, 1) != 0)
		{
			return;
		}

		// A process that left before its channel failed broke nothing.
		Violation = ending ? SshMonitorViolation.None : violation;

		Dictionary<string, string> properties = new(StringComparer.Ordinal) { ["violation"] = violation.ToString() };

		if (type is { } request)
		{
			properties["request"] = request.ToString();
		}

		// First, so that nothing a plug-in does leaves the process running.
		try
		{
			kill();
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			properties["kill"] = "failed";
		}

		using CancellationTokenSource bound = new(RecordTime);

		try
		{
			if (audit is not null)
			{
				_ = await audit.RecordAsync(
					new SshAuditEvent
					{
						Type = SshAuditEventTypes.CONNECTION,
						Time = default,
						Outcome = SshAuditOutcome.Denied,
						Action = ACTION,
						RemoteEndPoint = remoteEndPoint,
						Properties = new ReadOnlyDictionary<string, string>(properties),
					},
					bound.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The attempt is still counted.
		}

		try
		{
			if (guard is not null && !ending)
			{
				await guard.RecordAsync(
					new SshAuthenticationAttempt { RemoteEndPoint = remoteEndPoint, Method = METHOD },
					SshServerAuthenticationDecision.Rejected,
					bound.Token).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			// The connection is closed already.
		}
	}
}
