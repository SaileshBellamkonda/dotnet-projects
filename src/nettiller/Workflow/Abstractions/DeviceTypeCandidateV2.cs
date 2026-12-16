// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow;

/// <summary>Represents one candidate device type found while detecting a device.</summary>
/// <param name="DeviceType">The device type key, for example <c>cisco_ios</c>.</param>
/// <param name="Accuracy">The confidence of the match, from 1 to 99. Higher is more confident; from 90 on, detection stops at the match by default.</param>
/// <remarks>
/// Every candidate is the name of a platform in the driver registry of the worker, so it can be used as the device type of a target. This is the workflow-serializable counterpart of
/// <c>GoldBull.NetTiller.Detection.DeviceTypeMatch</c>.
/// </remarks>
/// <seealso cref="DeviceDetectResultV2"/>
public sealed record DeviceTypeCandidateV2(string DeviceType, int Accuracy);
