// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The hybrid PortDown matrix on Huawei VRPv8, a commit-model platform whose driver pauses for seconds in every SSH session: a port that is up, and the complete bounce, once each.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[Trait("Category", "Slow")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers public test classes; every test of this class is inherited from its base class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelVrpV8Tests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelClassifyTests(fixture, lab)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["huawei_vrpv8"];
}
