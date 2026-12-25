// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance;

/// <summary>
/// Receives what a scan found for a device, to store it or to raise an alert.
/// </summary>
/// <remarks>
/// A sink is called again with the same key when a scan step is delivered again, so it has to treat a repeated key as the same result: replace it, or ignore it.
/// The message of an exception reaches logs, so it should quote no configuration text.
/// </remarks>
public interface IComplianceScanSink
{
	/// <summary>Publishes the result of a device.</summary>
	/// <param name="deviceReport">The compliance results, or <see langword="null"/> for a scan without a rule pack.</param>
	/// <param name="drift">The drift of the device, or <see langword="null"/> when the scan made none.</param>
	/// <param name="idempotencyKey">The key of the result, the same each time one scan step is delivered.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that completes when the result is published.</returns>
	Task PublishAsync(ComplianceDeviceReport? deviceReport, ConfigDrift? drift, string idempotencyKey, CancellationToken cancellationToken = default);
}
