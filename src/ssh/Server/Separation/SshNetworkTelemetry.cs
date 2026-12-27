// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Ssh.Server.Hosting;
using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// Brings what a network process measures of channels and sessions to the server's process, where the exporters are. The
/// rest of its telemetry the server's process measures itself.
/// </summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshNetworkTelemetry
{
	/// <summary>Listens for the spans of channels and sessions of this process until the listener is disposed.</summary>
	/// <param name="send">What sends one to the monitor; it does not wait and does not throw.</param>
	/// <returns>The listener.</returns>
	public static ActivityListener Forward(Action<SshMonitorSpan> send)
	{
		ActivityListener listener = new()
		{
			ShouldListenTo = static source => source.Name == SshServerTelemetry.NAME,
			Sample = static (ref ActivityCreationOptions<ActivityContext> options) =>
				options.Name is SshServerTelemetry.CHANNEL_SPAN or SshServerTelemetry.SESSION_SPAN
					? ActivitySamplingResult.AllData
					: ActivitySamplingResult.None,
			ActivityStopped = activity =>
			{
				if (Of(activity) is { } span)
				{
					send(span);
				}
			},
		};
		ActivitySource.AddActivityListener(listener);

		return listener;
	}

	private static SshMonitorSpan? Of(Activity activity)
	{
		bool session = activity.OperationName == SshServerTelemetry.SESSION_SPAN;
		object? reason = activity.GetTagItem(SshServerTelemetry.DISCONNECT_REASON);

		return activity.GetTagItem(session ? SshServerTelemetry.SESSION_REQUEST : SshServerTelemetry.CHANNEL_TYPE) is string value
			? SshMonitorSpan.Of(
				session,
				value,
				activity.GetTagItem(SshServerTelemetry.ERROR_TYPE) as string,
				reason is string named && Enum.TryParse(named, out SshDisconnectReason known) ? (uint)known : 0,
				activity.Duration)
			: null;
	}
}
