// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Detection;

/// <summary>
/// The outcome of one detection run: what the detector reported, and the lines it wrote to the device after the session was open.
/// </summary>
/// <param name="Result">The result of the detection.</param>
/// <param name="Written">The lines written during the detection, in order, each without its line break; empty when nothing was sent.</param>
internal sealed record DetectionRun(DeviceTypeDetectionResult Result, IReadOnlyList<string> Written);
