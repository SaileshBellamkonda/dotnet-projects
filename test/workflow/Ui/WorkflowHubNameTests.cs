// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Ui.Services;

namespace GoldBull.Workflow.Ui;

/// <summary>
/// Covers which names a task hub may have in an address, judged on the value the router decodes.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowHubNameTests
{
	[Theory]
	[InlineData("default")]
	[InlineData("hubs")]
	[InlineData("admin")]
	[InlineData("instances")]
	[InlineData("orders.v2")]
	[InlineData("a b#c?d%e")]
	[InlineData("..x")]
	[InlineData("x..")]
	[InlineData(".hidden")]
	[InlineData("...")]
	[InlineData("Bestellungen über 世界")]
	[InlineData("x")]
	public void AName_IsValid(string name)
		=> Assert.True(WorkflowHubName.IsValid(name));

	[Fact]
	public void AnyNameOf255Characters_IsValid()
		=> Assert.True(WorkflowHubName.IsValid(new string('h', 255)));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData(".")]
	[InlineData("..")]
	[InlineData("a/b")]
	[InlineData("/")]
	[InlineData("a\\b")]
	[InlineData("a\u0000b")]
	[InlineData("a\tb")]
	[InlineData("a\nb")]
	[InlineData("a\u007fb")]
	[InlineData("\u0085")]
	public void AName_IsNotValid(string? name)
		=> Assert.False(WorkflowHubName.IsValid(name));

	[Fact]
	public void AName_OfMoreThan255Characters_IsNotValid()
		=> Assert.False(WorkflowHubName.IsValid(new string('h', 256)));
}
