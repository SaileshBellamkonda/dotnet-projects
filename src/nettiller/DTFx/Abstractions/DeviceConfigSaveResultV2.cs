// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of saving a network device's configuration.
/// </summary>
/// <param name="Saved"><see langword="true"/> if the device reported the configuration as saved.</param>
/// <param name="Duration">The wall-clock time the save took.</param>
/// <remarks>
/// <para>
/// Returned by the standalone save activity. A failure is not reported as a result: the activity fails with an <c>[NT:Code]</c> reason,
/// <see cref="DeviceErrorCodes.UNSUPPORTED"/> for a device type that has no save command.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigSaveRequestV2"/>
public sealed record DeviceConfigSaveResultV2(bool Saved, TimeSpan Duration = default) : BaseResult;
