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
	/// Logs a phone call initiation failure with the specified phone number and status.
	/// </summary>
	/// <param name="logger">The <see cref="ILogger"/> instance.</param>
	/// <param name="phoneNumber">The phone number to which the call was attempted.</param>
	/// <param name="status">The status or error message associated with the failed call attempt.</param>
	[LoggerMessage(LogLevel.Error, "Phone call to {phoneNumber} failed to initiate. Status: {status}.")]
	public static partial void LogPhoneCallFailed(this ILogger logger, string phoneNumber, string status);

	/// <summary>
	/// Logs an SMS sending failure with the specified phone number and status.
	/// </summary>
	/// <param name="logger">The <see cref="ILogger"/> instance.</param>
	/// <param name="phoneNumber">The phone number to which the SMS was attempted to be sent.</param>
	/// <param name="status">The status or error message associated with the failed SMS attempt.</param>
	[LoggerMessage(LogLevel.Error, "SMS to {phoneNumber} failed to send. Status: {status}.")]
	public static partial void LogSmsFailed(this ILogger logger, string phoneNumber, string status);
}
