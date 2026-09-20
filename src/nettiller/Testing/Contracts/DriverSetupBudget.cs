// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing.Contracts;

/// <summary>
/// What a session of a platform may cost on the fake clock, per stage of its life: the time the session spends waiting for the device to settle.
/// </summary>
/// <remarks>
/// <para>
/// A quiet window (<see cref="TimingSpec.SetupSettle"/>, <see cref="TimingSpec.ModeCheckSettle"/>) is what a session spends to be sure that a device has finished drawing before it writes again. The fake clock makes the
/// cost exact, so a change that adds a window to a platform fails the scenario instead of showing up as a slower connect on a live node. A change that removes a window passes; lower the budget with it, so that the
/// saving cannot be given back unnoticed.
/// </para>
/// <para>Every stage defaults to zero, the budget of a platform that waits for nothing. The budget is per device type key, because the same platform costs more over Telnet (the login) than over SSH.</para>
/// </remarks>
public sealed record DriverSetupBudget
{
	/// <summary>Gets the most that opening a session may cost: login, setup commands and the search for the base prompt.</summary>
	/// <value>Zero by default.</value>
	public TimeSpan Open { get; init; }

	/// <summary>Gets the most that running the first command may cost.</summary>
	/// <value>Zero by default: the command settle time of a platform is zero.</value>
	public TimeSpan Command { get; init; }

	/// <summary>Gets the most that entering the configuration mode may cost.</summary>
	/// <value>Zero by default. It is ignored for a device that has no configuration mode in the sample (<see cref="DriverSetupSample.HasConfigMode"/>).</value>
	public TimeSpan EnterConfigMode { get; init; }

	/// <summary>Gets the most that leaving the configuration mode may cost.</summary>
	/// <value>Zero by default. It is ignored for a device that has no configuration mode in the sample.</value>
	public TimeSpan LeaveConfigMode { get; init; }

	/// <summary>Gets the most that closing the session may cost.</summary>
	/// <value>Zero by default.</value>
	public TimeSpan Close { get; init; }
}
