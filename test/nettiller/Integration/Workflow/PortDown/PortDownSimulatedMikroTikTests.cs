// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The PortDown matrix on MikroTik RouterOS 7, a platform with no configuration mode and no commit: <c>/interface disable</c> and <c>/interface enable</c> take effect when Enter is pressed, so a change is on the
/// device the moment it is typed, and nothing is staged, committed or saved. The status text is what a real RouterOS 7.23.8 printed for the interface listing, cut to the line of one interface. RouterOS accepts
/// only the exact name of an interface and has no err-disabled state, so the rows for an abbreviation and for err-disabled do not exist; it has a detection signature (the resource print), so the
/// detection rows do; the commit-lost rows run in the classes that take every commit-model platform.
/// </summary>
/// <param name="fixture">The host of this class.</param>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers public test classes; every test of this class is inherited from its base class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownSimulatedMikroTikTests(PortDownFixture fixture) : PortDownSimulatedBounceTests(fixture)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["mikrotik_routeros"];
}
