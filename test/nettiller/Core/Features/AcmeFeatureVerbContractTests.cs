// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core.Features;

/// <summary>
/// The feature-verb contract, run against the reference verbs of this assembly: verbs written the way a package outside NetTiller writes them, on the root builder and on two scope builders.
/// </summary>
/// <remarks>
/// Every scenario of the contract has a seam it applies to in <see cref="AcmeFeatureVerbHarness"/>, so none of them is reported as skipped. A package copies this class, supplies the verb sets of its own seams, and gets the same six
/// checks.
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class AcmeFeatureVerbContractTests : FeatureVerbContractTests
{
	/// <inheritdoc/>
	protected override IFeatureVerbContractHarness CreateHarness() => new AcmeFeatureVerbHarness();
}
