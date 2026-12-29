// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Configuration;

namespace GoldBull.Workflow.Api;

/// <summary>Proves that the lists of a chat service are closed, and that only the two chat services have settings.</summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WorkflowChatOptionsTests
{
	[Theory]
	[InlineData("tenant-a", true)]
	[InlineData("TENANT-A", true)]
	[InlineData("tenant-b", false)]
	[InlineData(" ", false)]
	[InlineData(null, false)]
	public void ATenant_IsAllowedOnlyWhenItIsListed_WhateverItsCase(string? tenant, bool allowed)
	{
		WorkflowChatProviderOptions options = new();
		options.AllowedTenants.Add("tenant-a");
		options.AllowedTenants.Add(" ");

		Assert.Equal(allowed, options.AllowsTenant(tenant));
	}

	[Theory]
	[InlineData("orders", true)]
	[InlineData("Orders", false)]
	[InlineData("billing", false)]
	[InlineData(" ", false)]
	[InlineData(null, false)]
	public void ATaskHub_IsAllowedOnlyWhenItIsListed_CharacterByCharacter(string? taskHub, bool allowed)
	{
		WorkflowChatProviderOptions options = new();
		options.AllowedTaskHubs.Add("orders");
		options.AllowedTaskHubs.Add(" ");

		Assert.Equal(allowed, options.AllowsTaskHub(taskHub));
	}

	[Fact]
	public void TheSettingsOfAService_AreItsOwn_AndAnUnknownServiceHasNone()
	{
		WorkflowChatApprovalOptions options = new() { Slack = new(), Teams = new() };

		Assert.Same(options.Slack, options.For(WorkflowChatProvider.Slack));
		Assert.Same(options.Teams, options.For(WorkflowChatProvider.Teams));
		Assert.Null(options.For((WorkflowChatProvider)int.MaxValue));
	}
}
