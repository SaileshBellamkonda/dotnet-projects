// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx;

/// <summary>
/// Represents the result of committing a network device's candidate configuration.
/// </summary>
/// <param name="Committed"><see langword="true"/> if the device reported the configuration as committed.</param>
/// <param name="Duration">The wall-clock time the commit took.</param>
/// <remarks>
/// <para>
/// Returned by the standalone commit activity when it succeeds. A commit that the device refuses, or that it does not confirm in time, is not reported here: the activity
/// fails with an <c>[NT:Code]</c> reason, <see cref="DeviceErrorCodes.CONFIG_REJECTED"/> or, when the outcome is not known,
/// <see cref="DeviceErrorCodes.COMMIT_OUTCOME_UNKNOWN"/>, which is non-retriable because the state of the device has to be verified before anything is sent again.
/// </para>
/// </remarks>
/// <seealso cref="DeviceConfigCommitRequestV2"/>
public sealed record DeviceConfigCommitResultV2(bool Committed, TimeSpan Duration = default) : BaseResult;
