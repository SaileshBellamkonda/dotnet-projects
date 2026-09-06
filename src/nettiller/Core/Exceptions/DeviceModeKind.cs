// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Exceptions;

/// <summary>
/// Which device mode a <see cref="DeviceModeException"/> failed to enter or leave.
/// </summary>
/// <remarks>
/// <para>
/// The value is carried by <see cref="DeviceModeException.Kind"/>. The distinction exists because the causes differ: <see cref="Enable"/> is a credential problem (a
/// wrong or missing enable secret), which a retry would only repeat, whereas <see cref="Config"/> concerns the configuration mode itself. The workflow steps report
/// <see cref="Enable"/> as an authentication failure and every other value as a rejected configuration.
/// </para>
/// </remarks>
public enum DeviceModeKind
{
	/// <summary>The mode is not known; treat it as a configuration mode failure.</summary>
	Unknown = 0,

	/// <summary>Enable (privileged) mode could not be entered, typically because the enable secret was wrong or missing. Failing to leave enable mode is <see cref="Unknown"/>.</summary>
	Enable = 1,

	/// <summary>Configuration mode could not be entered or left.</summary>
	Config = 2,
}
