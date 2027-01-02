// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Builder;

/// <summary>Proves which step names are published step names: the reserved prefix at the start, or after a service key and a slash.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowPublishedStepsTests
{
	[Theory]
	[InlineData("RestPublished/crm/get")]
	[InlineData("RestPublished/")]
	[InlineData("orders/RestPublished/crm/get")]
	[InlineData("orders/eu/RestPublished/crm/get")]
	public void IsPublished_NameUnderTheReservedPrefix_WithOrWithoutAKey_IsTrue(string name)
		=> Assert.True(WorkflowPublishedSteps.IsPublished(name));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("RestPublished")]
	[InlineData("Rest/crm/get")]
	[InlineData("restpublished/crm/get")]
	[InlineData("MyRestPublished/crm/get")]
	[InlineData("orders/MyRestPublished/crm/get")]
	public void IsPublished_AnyOtherName_IsFalse(string? name)
		=> Assert.False(WorkflowPublishedSteps.IsPublished(name));
}
