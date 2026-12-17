// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>Represents the result of reading the port-state profile of a platform.</summary>
/// <param name="Profile">
/// The profile of the platform, or <see langword="null"/> when the platform has none: a platform whose interfaces the port-down flow does not inspect (the generic driver, the terminal servers, the wireless controller that
/// shares the driver of Cisco IOS, a device type that no driver of the worker is registered for).
/// </param>
/// <remarks>
/// <para>
/// A platform without a profile is an answer, not a failure: the activity returns <see langword="null"/> and the port-down orchestration ends the device as unsupported. Nothing about the device travels in this result or in the
/// orchestration history, only the commands and the patterns of the platform.
/// </para>
/// </remarks>
/// <seealso cref="PortProfileRequestV2"/>
public sealed record PortProfileResultV2(PortProfileV2? Profile = null) : BaseResult;
