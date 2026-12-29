// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Telemetry;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The log messages of the package. None holds text of a device or of a request.</summary>
/// <remarks>The event ids 7100 to 7199 are the block of the package (<see cref="Block"/>), inside the ids that NetTiller keeps for packages.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static partial class NetConfLog
{
	internal const string OWNER = NetConfBuilderExtensions.OWNER;

	internal const int FIRST = 7100;

	internal const int LAST = 7199;

	internal const int LOCK_NOT_RELEASED = 7100;

	internal const int CLEANUP_FAILED = 7101;

	internal const int UNTRUSTED_SERVER_ALLOWED = 7102;

	internal const int DEVICE_TYPE_UNKNOWN = 7103;

	internal static LogEventRange Block { get; } = new("Protocol (NETCONF)", FIRST, LAST);

	[LoggerMessage(EventId = LOCK_NOT_RELEASED, EventName = "NetConfLockNotReleased", Level = LogLevel.Warning, Message = "A NETCONF session is closed with a lock that was not released; closing it releases the lock.")]
	internal static partial void LockNotReleased(ILogger logger);

	[LoggerMessage(EventId = CLEANUP_FAILED, EventName = "NetConfCleanupFailed", Level = LogLevel.Warning, Message = "The NETCONF lock or candidate could not be cleaned up; the session is closed, which releases its lock.")]
	internal static partial void CleanupFailed(ILogger logger);

	[LoggerMessage(EventId = UNTRUSTED_SERVER_ALLOWED, EventName = "NetConfUntrustedServerCertificateAllowed", Level = LogLevel.Warning, Message = "A NETCONF server is accepted without any check of its certificate, because Tls.AllowUntrustedServerCertificate is set.")]
	internal static partial void UntrustedServerCertificateAllowed(ILogger logger);

	[LoggerMessage(EventId = DEVICE_TYPE_UNKNOWN, EventName = "NetConfDeviceTypeUnknown", Level = LogLevel.Warning, Message = "The NETCONF device named no module or could not be read, so the device type is unknown.")]
	internal static partial void DeviceTypeUnknown(ILogger logger);
}
