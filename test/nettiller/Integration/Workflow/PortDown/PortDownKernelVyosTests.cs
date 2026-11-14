// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Workflow;

/// <summary>
/// The hybrid PortDown matrix on VyOS, a commit-model platform whose sessions are slower than most (a bounce is nine of them, about 40 seconds): the complete bounce, once.
/// </summary>
/// <param name="fixture">The host of this class.</param>
/// <param name="lab">The kernel lab of the assembly.</param>
[Trait("Category", "Docker")]
[Trait("Category", "Slow")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers public test classes; every test of this class is inherited from its base class.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PortDownKernelVyosTests(KernelPortDownFixture fixture, KernelLabFixture lab) : PortDownKernelRestoreTests(fixture, lab)
{
	/// <summary>Gets the platforms of the class.</summary>
	public static new TheoryData<string> Platforms => ["vyos"];
}
