// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Source-generated log messages of the session lease and of the capability providers its facilities come from (event ids 6100 to 6103, and 10000 to 10001, see <see cref="NetTillerLogEvents"/>).
/// </summary>
/// <remarks>
/// <para>
/// This is one part of a partial class. Templates are fixed text and the arguments are bounded values: never a host, credentials, device output, or exception text. A failure of a provider is described by the bounded type
/// name of the exception, because a plugin is code of a third party and nothing it wrote may reach a log through NetTiller.
/// </para>
/// </remarks>
internal static partial class NetTillerLog
{
	/// <summary>Logs that the lease coordinator lost a lease while a caller held it, and that the connection was cut.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	[LoggerMessage(NetTillerLogEvents.Lease.LEASE_LOST, LogLevel.Warning, "A device lease was lost while a caller held it, so its connection was cut. DeviceType={DeviceType}.", EventName = "DeviceLeaseLost")]
	internal static partial void DeviceLeaseLost(ILogger logger, string deviceType);

	/// <summary>Logs that the lease store could not be reached when a lease was asked for.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="policy">The failure policy of the request, which decided whether the request was refused or granted under the local limit.</param>
	/// <param name="exceptionType">The bounded type name of the failure, or a fixed word when the store gave an answer that contradicts its status.</param>
	[LoggerMessage(NetTillerLogEvents.Lease.LEASE_STORE_UNAVAILABLE, LogLevel.Warning, "The lease store could not be reached. Policy={Policy}, ExceptionType={ExceptionType}.", EventName = "LeaseStoreUnavailable")]
	internal static partial void LeaseStoreUnavailable(ILogger logger, DeviceLeaseFailurePolicy policy, string exceptionType);

	/// <summary>Logs that a renewal of a lease failed in the lease store.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="policy">The failure policy of the lease, which decides whether repeated failures lose it.</param>
	/// <param name="exceptionType">The bounded type name of the failure.</param>
	[LoggerMessage(NetTillerLogEvents.Lease.LEASE_RENEWAL_FAILED, LogLevel.Warning, "A renewal of a device lease failed. Policy={Policy}, ExceptionType={ExceptionType}.", EventName = "LeaseRenewalFailed")]
	internal static partial void LeaseRenewalFailed(ILogger logger, DeviceLeaseFailurePolicy policy, string exceptionType);

	/// <summary>Logs that the release of a lease failed in the lease store, so its slots lapse by their time-to-live.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="exceptionType">The bounded type name of the failure.</param>
	[LoggerMessage(NetTillerLogEvents.Lease.LEASE_RELEASE_FAILED, LogLevel.Warning, "The release of a device lease failed, so its slots lapse by their time-to-live. ExceptionType={ExceptionType}.", EventName = "LeaseReleaseFailed")]
	internal static partial void LeaseReleaseFailed(ILogger logger, string exceptionType);

	/// <summary>Logs that an endpoint protocol carried on a channel was given none.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="protocol">The key of the endpoint protocol.</param>
	/// <param name="deviceType">The bounded device type.</param>
	[LoggerMessage(NetTillerLogEvents.Lease.ENDPOINT_CHANNEL_UNAVAILABLE, LogLevel.Warning, "An endpoint protocol is carried on a channel, and the session protocol of its credential domain offers none, so its connect step got no channel. Protocol={Protocol}, DeviceType={DeviceType}.", EventName = "EndpointChannelUnavailable")]
	internal static partial void EndpointChannelUnavailable(ILogger logger, string protocol, string deviceType);

	/// <summary>Logs that a host is leased under two identities because no device key ties them together.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="host">The host.</param>
	[LoggerMessage(NetTillerLogEvents.Lease.DEVICE_UNDER_TWO_IDENTITIES, LogLevel.Warning, "A host is leased under more than one identity, so its slots, circuit breaker and lockout count it as separate devices. Set DeviceTarget.DeviceKey for a device that is reached by more than one protocol. Host={Host}.", EventName = "DeviceUnderTwoIdentities")]
	internal static partial void DeviceUnderTwoIdentities(ILogger logger, string host);

	/// <summary>Logs that a capability provider failed while a lease asked it for a facility.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="exceptionType">The bounded type name of the failure.</param>
	[LoggerMessage(NetTillerLogEvents.Features.CAPABILITY_PROVIDER_FAILED, LogLevel.Warning, "A capability provider failed. DeviceType={DeviceType}, ExceptionType={ExceptionType}.", EventName = "CapabilityProviderFailed")]
	internal static partial void CapabilityProviderFailed(ILogger logger, string deviceType, string exceptionType);

	/// <summary>Logs that a facility failed to dispose, or did not finish within the close bound, when its lease ended.</summary>
	/// <param name="logger">The logger.</param>
	/// <param name="deviceType">The device type (bounded).</param>
	/// <param name="exceptionType">The bounded type name of the failure, or a fixed word when the dispose was abandoned.</param>
	[LoggerMessage(NetTillerLogEvents.Features.FACILITY_DISPOSE_FAILED, LogLevel.Warning, "A facility of a device lease could not be disposed. DeviceType={DeviceType}, ExceptionType={ExceptionType}.", EventName = "FacilityDisposeFailed")]
	internal static partial void FacilityDisposeFailed(ILogger logger, string deviceType, string exceptionType);
}
