// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Api.Chat;

using Microsoft.AspNetCore.Authentication;

namespace GoldBull.Workflow.Api;

/// <summary>Proves that a host whose chat approvals cannot work fails at start, and says why.</summary>
[Collection(nameof(WorkflowApiCollection))]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ChatApprovalRegistrationTests
{
	[Fact]
	public void ACompleteSlackSetUp_Starts()
	{
		using ChatTestHost host = new();

		Assert.NotNull(host.Services);
	}

	[Fact]
	public void WithoutTheConnectionServices_TheHostFailsAtStart()
	{
		using ChatTestHost host = new() { RegisterConnections = false };

		AssertStartFails(host, "AddConnections");
	}

	[Theory]
	[InlineData("", "Slack:Connection")]
	[InlineData("missing", "'missing'")]
	public void WithoutItsNamedConnection_TheHostFailsAtStart(string connection, string named)
	{
		using ChatTestHost host = new();
		host.Options.Slack!.Connection = connection;

		AssertStartFails(host, named);
	}

	[Fact]
	public void WithNoChatServiceSet_TheHostFailsAtStart()
	{
		using ChatTestHost host = new();
		host.Options.Slack = null;

		AssertStartFails(host, "neither Slack nor Teams");
	}

	[Fact]
	public void TeamsSetAfterTheRegistration_WhichLeavesNoSchemeForItsBot_FailsAtStart()
	{
		ChatTestHost? built = null;
		using ChatTestHost host = new(services: _ => SetTeams(built!));
		built = host;

		AssertStartFails(host, WorkflowChatSchemes.TEAMS);
	}

	[Fact]
	public async Task TeamsSetAtTheRegistration_StartsWithTheSchemeOfItsBot()
	{
		using ChatTestHost host = new();
		SetTeams(host);

		IAuthenticationSchemeProvider schemes = host.Services.GetRequiredService<IAuthenticationSchemeProvider>();

		Assert.NotNull(await schemes.GetSchemeAsync(WorkflowChatSchemes.TEAMS).ConfigureAwait(true));
	}

	private static void SetTeams(ChatTestHost host)
	{
		host.Options.Teams = new WorkflowChatProviderOptions { Connection = "teams" };
		host.Options.Slack = null;
	}

	private static void AssertStartFails(ChatTestHost host, string named)
	{
		InvalidOperationException failure = Assert.Throws<InvalidOperationException>(() => host.Services);
		Assert.Contains(named, failure.Message, StringComparison.Ordinal);
	}
}
