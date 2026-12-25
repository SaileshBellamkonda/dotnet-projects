// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Tunnels.Socks5;

/// <summary>
/// The spans and metrics of the SOCKS5 endpoint, under the activity source and the meter
/// <c>GoldBull.Ssh.Tunnels.Socks5</c>.
/// </summary>
/// <remarks>
/// <para>
/// No tag names a host, a port, a user or anything that was forwarded; an error is named by its type.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshSocks5Telemetry
{
	private const string NAME = "GoldBull.Ssh.Tunnels.Socks5";
	private const string ERROR_TYPE = "error.type";
	private const string REPLY = "ssh.socks.reply";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly UpDownCounter<long> OpenConnections =
		Instruments.CreateUpDownCounter<long>("ssh.forwarding.connections", "{connection}", "The SOCKS connections that are being forwarded.");

	private static readonly Counter<long> Attempts =
		Instruments.CreateCounter<long>("ssh.forwarding.attempts", "{attempt}", "The SOCKS requests that were answered.");

	/// <summary>Starts the span of opening the channel of one request.</summary>
	public static Activity? StartOpen() => Source.StartActivity("ssh.forwarding.open", ActivityKind.Client);

	public static void CountOpen(int change) => OpenConnections.Add(change);

	public static void CountForwarded() => Attempts.Add(1, new KeyValuePair<string, object?>(REPLY, (int)SshSocks5Handshake.SUCCEEDED));

	public static void CountRefused(byte reply) => Attempts.Add(1, new KeyValuePair<string, object?>(REPLY, (int)reply));

	/// <summary>Marks the span of an open that failed.</summary>
	public static void Fail(Activity? span, Exception failure)
	{
		span?.SetTag(ERROR_TYPE, ErrorType(failure)).SetStatus(ActivityStatusCode.Error);
	}

	/// <summary>Gets the name an error is reported under: its type, which only code decides.</summary>
	public static string ErrorType(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;
}
