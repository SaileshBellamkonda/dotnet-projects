// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Capabilities;

/// <summary>
/// Turns what the facilities of one lease report about themselves into a metric and a log entry, each bounded: the device type and the type name of a failure, nothing a plugin or a device wrote.
/// </summary>
/// <param name="telemetry">The telemetry that counts the provider failures.</param>
/// <param name="logger">The logger of the client, or <see langword="null"/> for none.</param>
/// <param name="deviceType">The device type of the lease.</param>
internal sealed class LeaseEvents(NetTillerTelemetry telemetry, ILogger? logger, string deviceType) : ICapabilityEvents
{
	/// <inheritdoc/>
	public void ProviderFailed(string exceptionType)
	{
		telemetry.CapabilityFailed(deviceType);
		if (logger is not null)
		{
			NetTillerLog.CapabilityProviderFailed(logger, NetTillerTelemetry.BoundDeviceType(deviceType), exceptionType);
		}
	}

	/// <inheritdoc/>
	public void FacilityDisposeFailed(string exceptionType)
	{
		if (logger is not null)
		{
			NetTillerLog.FacilityDisposeFailed(logger, NetTillerTelemetry.BoundDeviceType(deviceType), exceptionType);
		}
	}
}
