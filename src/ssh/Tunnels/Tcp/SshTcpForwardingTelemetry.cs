// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Tunnels.Tcp;

/// <summary>
/// The spans and metrics of TCP forwarding, under the activity source and the meter <c>GoldBull.Ssh.Tunnels.Tcp</c>.
/// </summary>
/// <remarks>
/// <para>
/// No tag names a host, a port, a user or anything that was forwarded; an error is named by its type.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshTcpForwardingTelemetry
{
	/// <summary>A connection made to a target.</summary>
	public const string TARGET = "target";

	/// <summary>A connection that a listener on this side took.</summary>
	public const string LISTENER = "listener";

	private const string NAME = "GoldBull.Ssh.Tunnels.Tcp";
	private const string ERROR_TYPE = "error.type";
	private const string SIDE = "ssh.forwarding.side";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly UpDownCounter<long> OpenConnections =
		Instruments.CreateUpDownCounter<long>("ssh.forwarding.connections", "{connection}", "The TCP connections of forwardings that are open.");

	private static readonly Counter<long> Attempts =
		Instruments.CreateCounter<long>("ssh.forwarding.attempts", "{attempt}", "The connections that were to be forwarded.");

	/// <summary>Starts the span of one connect to a target.</summary>
	public static Activity? StartConnect() =>
		Source.StartActivity("ssh.forwarding.connect", ActivityKind.Client)?.SetTag("network.transport", "tcp");

	/// <summary>Starts the span of carrying a connection that a listener took to the channel that forwards it.</summary>
	public static Activity? StartForward() => Source.StartActivity("ssh.forwarding.open", ActivityKind.Client);

	public static void CountOpen(string side, int change) => OpenConnections.Add(change, new KeyValuePair<string, object?>(SIDE, side));

	/// <summary>Counts an attempt, and marks its span when it failed.</summary>
	public static void CountAttempt(string side, Activity? span, Exception? failure)
	{
		TagList tags = new() { { SIDE, side } };

		if (failure is not null)
		{
			string type = ErrorType(failure);
			tags.Add(ERROR_TYPE, type);
			span?.SetTag(ERROR_TYPE, type).SetStatus(ActivityStatusCode.Error);
		}

		Attempts.Add(1, tags);
	}

	/// <summary>Gets the name an error is reported under: its type, which only code decides.</summary>
	public static string ErrorType(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;
}
