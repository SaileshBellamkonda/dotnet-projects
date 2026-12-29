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
	public void TeamsWithoutTheSchemeOfItsBot_FailsAtStart()
	{
		using ChatTestHost host = new();
		SetTeams(host);

		AssertStartFails(host, WorkflowChatSchemes.TEAMS);
	}

	[Fact]
	public void TeamsWithTheSchemeOfItsBot_Starts()
	{
		// Any handler will do: the start only asks whether the scheme is there.
		using ChatTestHost host = new(services: static services => services.AddAuthentication()
			.AddScheme<AuthenticationSchemeOptions, StandInHandler>(WorkflowChatSchemes.TEAMS, static _ => { }));
		SetTeams(host);

		Assert.NotNull(host.Services);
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

	[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes",
		Justification = "Created by the authentication services from the scheme that names it.")]
	internal sealed class StandInHandler(Microsoft.Extensions.Options.IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, System.Text.Encodings.Web.UrlEncoder encoder)
		: AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
	{
		protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
	}
}
