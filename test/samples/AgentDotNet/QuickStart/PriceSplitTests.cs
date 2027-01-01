// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using CsCheck;

namespace GoldBull.AgentDotNet.QuickStart;

/// <summary>
/// Property tests of <see cref="PriceSplit"/>.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PriceSplitTests
{
	/// <summary>
	/// Verifies that the shares add up to the amount and differ by at most one cent.
	/// </summary>
	[Fact]
	public void Split_AnyAmount_SharesAddUpAndAreEven()
		=> Gen.Select(Gen.Int[0, 1_000_000], Gen.Int[1, 50]).Sample(static (totalCents, parts) =>
		{
			int[] shares = PriceSplit.Split(totalCents, parts);
			return shares.Length == parts && shares.Sum() == totalCents && shares.Max() - shares.Min() <= 1;
		});
}
