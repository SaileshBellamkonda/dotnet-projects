// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.CompilerServices;

namespace GoldBull.NetTiller.Drivers.PaloAlto.Tests;

/// <summary>Tests how the commit options of PAN-OS are judged and become the commit line and the parts told to the write gate.</summary>
public sealed class PanOsComposedCommitTests
{
	private readonly PaloAltoPanosDriver _driver = new();

	[Theory]
	[InlineData(false, false, false, false, null, null, "commit")]
	[InlineData(false, false, false, false, "nightly", null, "commit description \"nightly\"")]
	[InlineData(false, false, false, false, "  ", "", "commit description \"  \"")]
	[InlineData(true, false, false, false, null, null, "commit force")]
	[InlineData(false, true, false, false, null, null, "commit partial device-and-network excluded")]
	[InlineData(false, false, true, false, null, null, "commit partial policy-and-objects excluded")]
	[InlineData(false, false, false, true, null, null, "commit partial no-vsys")]
	[InlineData(false, false, false, false, null, "vsys1", "commit partial vsys vsys1")]
	[InlineData(true, true, true, true, "all of it", "vsys1", "commit description \"all of it\" force partial vsys vsys1 no-vsys device-and-network excluded policy-and-objects excluded")]
	public void PlanOfOptionsWritesEachWordOnlyWhenAskedFor(bool force, bool deviceAndNetwork, bool policyAndObjects, bool noVsys, string? comment, string? vsys, string expected)
	{
		PaloAltoPanosCommitOptions options = new()
		{
			Force = force,
			Partial = deviceAndNetwork || policyAndObjects || noVsys || !string.IsNullOrEmpty(vsys),
			ExcludeDeviceAndNetwork = deviceAndNetwork,
			ExcludePolicyAndObjects = policyAndObjects,
			NoVsys = noVsys,
			Comment = comment,
			Vsys = vsys,
		};

		Assert.Equal(expected, _driver.PlanOf(options).Line);
	}

	[Theory]
	[InlineData("excluded")]
	[InlineData("no-vsys")]
	[InlineData("device-and-network")]
	[InlineData("policy-and-objects")]
	public void PlanOfVsysNamedLikeAWordOfTheLineWritesTheNameAsGiven(string name)
	{
		PaloAltoPanosCommitOptions options = new() { Partial = true, Vsys = name };

		Assert.Equal($"commit partial vsys {name}", _driver.PlanOf(options).Line);
		Assert.Equal([name], PartsOf(null, options));
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public void PlanOfPartialCommitThatNamesNothingIsRefused(string? vsys)
	{
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => _driver.PlanOf(new PaloAltoPanosCommitOptions { Partial = true, Force = true, Vsys = vsys }));

		Assert.Equal("options", refusal.ParamName);
		Assert.Contains("must name what it commits", refusal.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(false, "bad name", "a\"b", "only for a partial commit")]
	[InlineData(true, "bad name", "a\"b", "virtual system name")]
	[InlineData(true, "vsys1", "a\"b", "commit comment")]
	[InlineData(true, null, "a\\b", "commit comment")]
	public void PlanOfSeveralFaultsReportsTheFirstWithoutQuotingTheTexts(bool partial, string? vsys, string comment, string expected)
	{
		ArgumentException refusal = Assert.Throws<ArgumentException>(() => _driver.PlanOf(new PaloAltoPanosCommitOptions { Partial = partial, Vsys = vsys, Comment = comment }));

		Assert.Contains(expected, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(comment, refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("bad name", refusal.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void PartsOfEveryPartOfAPartialCommitListsTheNamesInLineOrder()
	{
		PaloAltoPanosCommitOptions options = new() { Partial = true, Vsys = "vsys1", NoVsys = true, ExcludeDeviceAndNetwork = true, ExcludePolicyAndObjects = true };

		Assert.Equal(["vsys1", "no-vsys", "device-and-network", "policy-and-objects"], PartsOf(null, options));
	}

	[Fact]
	public void PartsOfCommitThatIsNotPartialListsNothing() =>
		Assert.Empty(PartsOf(null, new PaloAltoPanosCommitOptions { Force = true, Comment = "vsys1" }));

	[UnsafeAccessor(UnsafeAccessorKind.StaticMethod, Name = "PartsOf")]
	private static extern List<string> PartsOf(PaloAltoPanosDriver? driver, PaloAltoPanosCommitOptions options);
}
