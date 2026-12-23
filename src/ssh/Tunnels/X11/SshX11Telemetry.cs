// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace GoldBull.Ssh.Tunnels.X11;

/// <summary>The spans and metrics of X11 forwarding. No tag holds a cookie, a display or an address.</summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshX11Telemetry
{
	/// <summary>The side of a connection made to the display.</summary>
	public const string TARGET = "target";

	/// <summary>The side of a connection a program made to a server's display.</summary>
	public const string LISTENER = "listener";

	private const string NAME = "GoldBull.Ssh.Tunnels.X11";
	private const string ERROR_TYPE = "error.type";
	private const string SIDE = "ssh.forwarding.side";

	private static readonly ActivitySource Source = new(NAME);
	private static readonly Meter Instruments = new(NAME);

	private static readonly UpDownCounter<long> OpenConnections =
		Instruments.CreateUpDownCounter<long>("ssh.forwarding.connections", "{connection}", "The X11 connections of forwardings that are open.");

	private static readonly Counter<long> Attempts =
		Instruments.CreateCounter<long>("ssh.forwarding.attempts", "{attempt}", "The connections that were to be forwarded.");

	public static Activity? StartForward() => Source.StartActivity("ssh.forwarding.open", ActivityKind.Client);

	public static void CountOpen(string side, int change) => OpenConnections.Add(change, new KeyValuePair<string, object?>(SIDE, side));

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

	public static string ErrorType(Exception failure) => failure.GetType().FullName ?? failure.GetType().Name;
}
