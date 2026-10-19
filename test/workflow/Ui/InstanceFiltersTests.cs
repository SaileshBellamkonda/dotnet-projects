// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>Covers how the choice to list hidden instances goes into the query of the list's address and comes out of it.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class InstanceFiltersTests
{
	[Fact]
	public void WithoutTheParameter_HiddenInstancesAreNotListed()
	{
		Assert.False(InstanceFilters.None.ShowHidden);
		Assert.False(InstanceFilters.FromQueryString(string.Empty).ShowHidden);
		Assert.False(InstanceFilters.From("http://localhost/workflow/instances?name=Order").ShowHidden);
	}

	[Theory]
	[InlineData("true")]
	[InlineData("True")]
	[InlineData("TRUE")]
	public void TheParameterSetToTrue_IsReadInAnyCasing(string value)
		=> Assert.True(InstanceFilters.FromQueryString("showHidden=" + value).ShowHidden);

	[Theory]
	[InlineData("")]
	[InlineData("false")]
	[InlineData("1")]
	[InlineData("yes")]
	public void AnyOtherValue_IsIgnored(string value)
		=> Assert.False(InstanceFilters.FromQueryString("showHidden=" + value).ShowHidden);

	[Fact]
	public void TheQueryString_HoldsTheChoiceOnlyWhenItIsMade()
	{
		InstanceFilters shown = InstanceFilters.None with { NamePrefix = "Order", ShowHidden = true };

		Assert.Equal("name=Order&showHidden=true", shown.ToQueryString());
		Assert.Equal(shown, InstanceFilters.FromQueryString(shown.ToQueryString()));
		Assert.Equal("name=Order", (shown with { ShowHidden = false }).ToQueryString());
		Assert.Null((shown with { ShowHidden = false }).ToQuery()[InstanceFilters.SHOW_HIDDEN_PARAMETER]);
	}

	[Fact]
	public void TheChoice_CountsAsAFilterAndTheOrderDoesNot()
	{
		Assert.False((InstanceFilters.None with { ShowHidden = true }).IsDefault);
		Assert.True((InstanceFilters.None with { Sort = InstanceFilters.OLDEST_FIRST }).IsDefault);
		Assert.False((InstanceFilters.None with { Sort = InstanceFilters.OLDEST_FIRST, ShowHidden = true }).IsDefault);
	}
}
