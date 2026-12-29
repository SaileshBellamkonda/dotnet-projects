// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Tests of <c>AddTeamsWorkflowApprovalGate</c>, over the real connection services where a card is sent.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsWorkflowApprovalGateRegistrationTests
{
	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("", "bot", "19:abc", null, "TaskHub")]
	[InlineData("default", " ", "19:abc", null, "Routes")]
	[InlineData("default", "bot", " ", null, "Routes")]
	[InlineData("default", "hook", null, null, "ApprovalsScreenAddress")]
	[InlineData("default", "hook", null, "http://screens.example.test/", "ApprovalsScreenAddress")]
	[InlineData("default", "hook", null, "https://screens.example.test/?tenant=1", "ApprovalsScreenAddress")]
	[InlineData("default", "hook", null, "https://screens.example.test/#top", "ApprovalsScreenAddress")]
	[InlineData("default", "hook", null, "https://user@screens.example.test/", "ApprovalsScreenAddress")]
	[InlineData("default", "bot", "19:abc", "/app/", "ApprovalsScreenAddress")]
	public void IncompleteOptions_FailAtStart(string taskHub, string connection, string? conversation, string? screen, string named)
	{
		using ServiceProvider provider = Register(options =>
		{
			options.TaskHub = taskHub;
			options.ApprovalsScreenAddress = screen is null ? null : new Uri(screen, UriKind.RelativeOrAbsolute);
			options.Routes["operations"] = new TeamsApprovalRoute { Connection = connection, ConversationId = conversation };
		});

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("TeamsWorkflowApprovalGateOptions." + named, failure.Message, StringComparison.Ordinal);
	}

	// Only a webhook card links to the screen, so a host with bot routes alone needs none.
	[Theory]
	[InlineData("bot", "19:abc", null)]
	[InlineData("hook", null, "https://screens.example.test/app/")]
	public void CompleteOptions_PassTheStartCheck(string connection, string? conversation, string? screen)
	{
		using ServiceProvider provider = Register(options =>
		{
			options.TaskHub = "default";
			options.ApprovalsScreenAddress = screen is null ? null : new Uri(screen);
			options.Routes["operations"] = new TeamsApprovalRoute { Connection = connection, ConversationId = conversation };
		});

		provider.GetRequiredService<IStartupValidator>().Validate();
		Assert.NotNull(provider.GetRequiredService<TeamsWorkflowApprovalGate>());
	}

	[Fact]
	public void WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddTeamsWorkflowApprovalGate(static options => options.TaskHub = "default");
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	// The gate registers the guards itself, for a host that has no Teams steps.
	[Theory]
	[InlineData("bot")]
	[InlineData("hook")]
	public async Task TheGateAlone_GuardsBothConnectionTypes(string name)
	{
		using ServiceProvider provider = Register(static options => options.TaskHub = "default");

		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>().GetAsync(name, Cancel).ConfigureAwait(true);

		Assert.True(connection?.AllowsStep("Teams/ApprovalGate"));
		Assert.False(connection?.AllowsStep("Http/Request"));
		Assert.Equal(2, provider.GetServices<IRateLimitHintParser>().Count(static parser => parser.ConnectionType.StartsWith("teams", StringComparison.Ordinal)));
	}

	// Two tenants behind one composite gate share the store, and each still shows the approval.
	[Fact]
	public async Task GatesUnderTwoKeys_EachPostTheirOwnCard()
	{
		using TeamsStepsServer server = new(
			TeamsStepsServer.Reply("200 OK", TeamsReplies.Token(TeamsConnectionHost.ACCESS_TOKEN)),
			TeamsStepsServer.Reply("201 Created", TeamsReplies.POSTED));
		using TeamsConnectionHost host = new(server.Address);

		await host.Gate("first").OpenAsync(TeamsGateHost.Request(), Cancel).ConfigureAwait(true);
		await host.Gate("second").OpenAsync(TeamsGateHost.Request(), Cancel).ConfigureAwait(true);

		Assert.Equal(2, server.Requests.Count(static line => line.Contains("/v3/conversations/", StringComparison.Ordinal)));
	}

	[Fact]
	public async Task ASecretInARefusalOfACard_IsInNeitherTheFailureNorTheLog()
	{
		using TeamsStepsServer server = new(
			TeamsStepsServer.Reply("200 OK", TeamsReplies.Token(TeamsConnectionHost.ACCESS_TOKEN)),
			TeamsStepsServer.Reply("403 Forbidden", TeamsReplies.Refused($"bad {TeamsConnectionHost.CLIENT_SECRET}", $"got {TeamsConnectionHost.ACCESS_TOKEN}")));
		using TeamsConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Gate("first").OpenAsync(TeamsGateHost.Request(), Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain(TeamsConnectionHost.CLIENT_SECRET, failure.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain(TeamsConnectionHost.ACCESS_TOKEN, failure.ToString(), StringComparison.Ordinal);
		Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
		Assert.All(host.Logs, static entry => Assert.DoesNotContain(TeamsConnectionHost.CLIENT_SECRET, entry, StringComparison.Ordinal));
		Assert.All(host.Logs, static entry => Assert.DoesNotContain(TeamsConnectionHost.ACCESS_TOKEN, entry, StringComparison.Ordinal));
	}

	private static ServiceProvider Register(Action<TeamsWorkflowApprovalGateOptions> configure)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Connections:bot:Type"] = "teamsbot", ["Connections:hook:Type"] = "teamswebhook" })
			.Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		services.AddTeamsWorkflowApprovalGate(configure);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
