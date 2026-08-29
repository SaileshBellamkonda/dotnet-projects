// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Notifications;

/// <summary>
/// Provides extension methods for <see cref="ILogger"/> that enable high-performance, source-generated logging
/// for this vendor's notification delivery failures.
/// </summary>
/// <remarks>
/// This static partial class leverages <see cref="LoggerMessageAttribute"/> for compile-time generation of
/// logging methods, eliminating boxing and reducing heap allocations.
/// </remarks>
/// <seealso cref="ILogger"/>
/// <seealso cref="LoggerMessageAttribute"/>
internal static partial class LogExtensions
{
	/// <summary>
	/// Logs a non-exceptional chat/webhook notification delivery failure (e.g. a provider-reported error in an
	/// otherwise-successful HTTP response) with the specified recipient and status.
	/// </summary>
	/// <param name="logger">The <see cref="ILogger"/> instance.</param>
	/// <param name="recipient">The channel ID, team/channel identifier, or webhook URL the notification was sent to.</param>
	/// <param name="status">The status or error message reported by the provider.</param>
	[LoggerMessage(LogLevel.Error, "Notification to {recipient} failed to send. Status: {status}.")]
	public static partial void LogNotificationFailed(this ILogger logger, string recipient, string status);
}
