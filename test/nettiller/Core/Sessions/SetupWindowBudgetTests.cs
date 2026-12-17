// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Contracts;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// The cost of a session in quiet windows, per platform, pinned as a budget: what opening a session, running the first command, entering and leaving the configuration mode and closing it may cost on the fake clock.
/// </summary>
/// <remarks>
/// <para>
/// A quiet window (<see cref="TimingSpec.SetupSettle"/>, <see cref="TimingSpec.ModeCheckSettle"/>: 200 ms) is what a session spends to be sure that a device has finished drawing before it writes again. The fake clock
/// makes the cost exact, so a change that adds a window to a platform fails here instead of showing up as a slower connect on a live node. A change that removes a window passes; lower the budget with it, so that the
/// saving cannot be given back unnoticed. The budgets are the numbers of the session-cost passage of <c>docs/guide/nettiller/07a-driver-catalogue.md</c> (section 7.1).
/// </para>
/// <para>
/// The first command of every platform costs no window (<see cref="TimingSpec.CommandSettle"/> is zero), and a platform without a configuration mode in the catalogue has no entry for entering and leaving it.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SetupWindowBudgetTests
{
	// Milliseconds on the fake clock, in the order: open, enter the configuration mode, leave it, close. Zero where the platform has no configuration mode in the catalogue.
	private static readonly Dictionary<string, (int Open, int Enter, int Leave, int Close)> _budgets = new(StringComparer.Ordinal)
	{
		["generic"] = (0, 0, 0, 0),
		["linux"] = (400, 1000, 800, 0),
		["vyos"] = (900, 600, 600, 0),
		["nokia_srl"] = (800, 0, 0, 200),

		// Derived, not measured: like linux, a one-line prompt and no setup step, so the open costs the window of the Enter that asks for the prompt and the window of the last read. RouterOS has no
		// configuration mode, so entering and leaving it cost nothing, and the close knows the base mode (the prompt shows the user mode) and writes the logout at once.
		["mikrotik_routeros"] = (400, 0, 0, 0),
		["frr"] = (600, 400, 400, 0),
		["juniper_junos"] = (1200, 600, 600, 0),
		["paloalto_panos"] = (1000, 600, 600, 0),
		["cisco_ios"] = (800, 400, 400, 0),
		["huawei"] = (800, 400, 400, 0),
		["huawei_vrpv8"] = (800, 600, 600, 0),
		["cisco_nxos"] = (800, 0, 0, 0),
		["arista_eos"] = (800, 0, 0, 0),
		["fortinet"] = (1600, 0, 0, 600),
		["cisco_xr"] = (800, 600, 600, 0),
		["cisco_asa"] = (2000, 600, 600, 0),
		["cisco_ios over telnet"] = (1200, 0, 0, 0),
		["generic over telnet"] = (0, 0, 0, 0),
	};

	/// <summary>Gets the budget of each device type, in milliseconds on the fake clock: open, enter the configuration mode, leave it, close.</summary>
	/// <value>The 18 rows; the built-in harness of the driver contract suite takes the expected budget of each scripted device from them.</value>
	internal static IReadOnlyDictionary<string, (int Open, int Enter, int Leave, int Close)> Budgets => _budgets;

	/// <summary>Gets the names of the scripted devices of the catalogue (<see cref="LatencyDevice.Id"/>).</summary>
	public static TheoryData<string> Platforms => [.. SetupLatencyDevices.All.Select(static device => device.Id)];

	/// <summary>
	/// Verifies that every platform of the catalogue has a budget, and that the budget names no platform the catalogue does not have, so that a new platform cannot join without a number.
	/// </summary>
	[Fact]
	public void Budgets_AndTheCatalogue_NameTheSamePlatforms()
	{
		// Arrange
		string[] catalogue = [.. SetupLatencyDevices.All.Select(static device => device.Id).Order(StringComparer.Ordinal)];

		// Act
		string[] budgeted = [.. _budgets.Keys.Order(StringComparer.Ordinal)];

		// Assert
		Assert.Equal(catalogue, budgeted);
	}

	/// <summary>
	/// Verifies, for every platform family, that opening a session, running the first command, entering and leaving the configuration mode and closing the session each cost no more fake time than the budget, and that
	/// the first command costs none. The measurement is the setup scenario of the driver contract suite, run for the platform of the device type with the scripted device of that device type only.
	/// </summary>
	/// <param name="deviceType">The name of the scripted device in the catalogue: the device type, and the protocol after it for a device reached over Telnet.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[MemberData(nameof(Platforms))]
	public async Task Session_OnEveryPlatform_StaysWithinItsBudgetOfQuietWindows(string deviceType)
	{
		// Arrange
		await using BuiltInDriverHarness harness = BuiltInDriverHarness.ForDeviceType(AllDrivers.Registry, deviceType);

		// Act / Assert
		await DriverContractScenarios.Find("Setup_OnTheFakeClock_StaysWithinTheExpectedBudget").RunAsync(harness, TestSessions.Token);
	}
}
