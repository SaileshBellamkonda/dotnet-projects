// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// The classification of one failure: its category, whether repeating the operation can succeed, and what it did to the device.
/// </summary>
/// <remarks>
/// <para>
/// The three members are the ones that every <see cref="NetTillerException"/> reports about itself (<see cref="NetTillerException.FailureKind"/>, <see cref="NetTillerException.IsRetriable"/> and
/// <see cref="NetTillerException.DeviceStateImpact"/>), so a classifier of foreign exceptions (<see cref="IFailureClassifier"/>) and an exception of NetTiller answer the same question with the same words.
/// </para>
/// </remarks>
/// <param name="Kind">The failure category.</param>
/// <param name="IsRetriable">Whether repeating the operation can succeed. A retriable failure is transient; it is not necessarily safe to repeat, which <paramref name="Impact"/> tells.</param>
/// <param name="Impact">What the failure did to the device, as far as the classifier knows; <see cref="DeviceStateImpact.Unknown"/> is the safe assumption.</param>
public readonly record struct FailureClassification(NetTillerFailureKind Kind, bool IsRetriable, DeviceStateImpact Impact);
