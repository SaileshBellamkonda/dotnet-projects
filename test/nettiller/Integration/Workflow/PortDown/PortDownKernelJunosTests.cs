// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The hybrid PortDown matrix on Juniper Junos, a commit-model platform with a shared candidate (the run opts in): the commit is what runs <c>ip link set</c> on the node.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers public test classes; every test of this class is inherited from its base class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelJunosTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelBounceTests(fixture, lab)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["juniper_junos"];
}
