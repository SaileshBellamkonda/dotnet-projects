// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Detection;

/// <summary>
/// Recognizes the platform of a device from an open session: the part of <see cref="INetTillerClient.DetectDeviceTypeAsync"/> that can be replaced.
/// </summary>
/// <remarks>
/// <para>
/// The client opens the session (a generic one, with no assumed prompt, so that any device can be asked), runs the detector on it, and closes it. The default implementation is
/// <see cref="SignatureDeviceTypeDetector"/>, which matches the replies of read-only commands against the signatures that the platforms of the registry carry. Register another implementation with the service
/// collection before <c>AddNetTiller</c> (or replace the registration) to recognize devices by other means, for example by a company inventory.
/// </para>
/// <para>
/// An implementation must not write a line that changes the configuration of the device, must bound its own time and output, and must not put text of the device in an exception message.
/// </para>
/// </remarks>
public interface IDeviceTypeDetector
{
	/// <summary>Detects the device type of the device behind a session.</summary>
	/// <param name="session">The session, opened with the generic driver. The detector uses it alone.</param>
	/// <param name="hintedDeviceType">A device type the caller suspects, or <see langword="null"/>. It only decides which probes go first and which session setup runs before them; it is not taken as the answer.</param>
	/// <param name="options">The tuning of the run.</param>
	/// <param name="cancellationToken">A token to observe while waiting for the operation to complete.</param>
	/// <returns>The ranked candidates; empty when nothing matched.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="session"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
	Task<DeviceTypeDetectionResult> DetectAsync(DeviceSession session, string? hintedDeviceType, DeviceTypeDetectionOptions options, CancellationToken cancellationToken = default);
}
