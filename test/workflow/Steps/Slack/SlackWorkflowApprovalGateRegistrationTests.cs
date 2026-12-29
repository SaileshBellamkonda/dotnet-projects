// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Tests of <c>AddSlackWorkflowApprovalGate</c>, over the real connection services where a card is sent.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackWorkflowApprovalGateRegistrationTests
{
	private static CancellationToken Cancel => TestContext.Current.CancellationToken;

	[Theory]
	[InlineData("", "slack", "C123ABC456", "TaskHub")]
	[InlineData("default", " ", "C123ABC456", "Connection")]
	[InlineData("default", "slack", " ", "Routes")]
	public void IncompleteOptions_FailAtStart(string taskHub, string connection, string channel, string named)
	{
		using ServiceProvider provider = Register(options =>
		{
			options.TaskHub = taskHub;
			options.Connection = connection;
			options.Routes["operations"] = channel;
		});

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("SlackWorkflowApprovalGateOptions." + named, failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void CompleteOptions_PassTheStartCheck()
	{
		using ServiceProvider provider = Register(static options => options.TaskHub = "default");

		provider.GetRequiredService<IStartupValidator>().Validate();
		Assert.NotNull(provider.GetRequiredService<SlackWorkflowApprovalGate>());
	}

	[Fact]
	public void WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddSlackWorkflowApprovalGate(static options => options.TaskHub = "default");
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	// The gate registers the guard itself, for a host that has no Slack steps.
	[Fact]
	public async Task TheGateAlone_GuardsTheConnectionType()
	{
		using ServiceProvider provider = Register(static options => options.TaskHub = "default");

		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>().GetAsync("slack", Cancel).ConfigureAwait(true);

		Assert.True(connection?.AllowsStep("Slack/ApprovalGate"));
		Assert.False(connection?.AllowsStep("Http/Request"));
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "slack");
	}

	// Two workspaces behind one composite gate share the store, and each still shows the approval.
	[Fact]
	public async Task GatesUnderTwoKeys_EachPostTheirOwnCard()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.POSTED));
		using SlackConnectionHost host = new(server.Address);

		await host.Gate("first").OpenAsync(SlackGateHost.Request(), Cancel).ConfigureAwait(true);
		await host.Gate("second").OpenAsync(SlackGateHost.Request(), Cancel).ConfigureAwait(true);

		Assert.Equal(2, server.Requests.Count);
	}

	[Fact]
	public async Task ASecretInARefusalOfACard_IsInNeitherTheFailureNorTheLog()
	{
		using SlackStepsServer server = new(SlackStepsServer.Reply("200 OK", SlackReplies.Refused($"bad {SlackConnectionHost.TOKEN}")));
		using SlackConnectionHost host = new(server.Address);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => host.Gate("first").OpenAsync(SlackGateHost.Request(), Cancel)).ConfigureAwait(true);

		Assert.DoesNotContain(SlackConnectionHost.TOKEN, failure.ToString(), StringComparison.Ordinal);
		Assert.Contains("[redacted]", failure.Message, StringComparison.Ordinal);
		Assert.All(host.Logs, static entry => Assert.DoesNotContain(SlackConnectionHost.TOKEN, entry, StringComparison.Ordinal));
	}

	private static ServiceProvider Register(Action<SlackWorkflowApprovalGateOptions> configure)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Connections:slack:Type"] = "slack" })
			.Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		services.AddSlackWorkflowApprovalGate(configure);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
