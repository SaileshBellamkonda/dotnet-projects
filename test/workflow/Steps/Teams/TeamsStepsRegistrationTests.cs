// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Teams;

/// <summary>Tests of <c>AddTeamsSteps</c>: keyed and unkeyed registration, the check when the host starts and the guarded connection types.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TeamsStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddTeamsSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<ITeamsSteps>());
		Assert.Null(provider.GetKeyedService<ITeamsSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddTeamsSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<ITeamsSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<ITeamsSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddTeamsSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddTeamsSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		new RecordingStepWorkerBuilder(services).AddTeamsSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	// With a service key the approval gate still calls under the unprefixed name.
	[Theory]
	[InlineData("bot", null, "Teams/PostMessage", true)]
	[InlineData("bot", null, "Teams/ApprovalGate", true)]
	[InlineData("bot", null, "Http/Request", false)]
	[InlineData("bot", null, "tenant-a/Teams/PostMessage", false)]
	[InlineData("bot", SERVICE_KEY, "tenant-a/Teams/PostMessage", true)]
	[InlineData("bot", SERVICE_KEY, "Teams/ApprovalGate", true)]
	[InlineData("bot", SERVICE_KEY, "tenant-b/Teams/PostMessage", false)]
	[InlineData("releases", null, "Teams/PostWebhookCard", true)]
	[InlineData("releases", null, "Teams/ApprovalGate", true)]
	[InlineData("releases", null, "Http/Request", false)]
	[InlineData("releases", SERVICE_KEY, "tenant-a/Teams/PostWebhookCard", true)]
	[InlineData("releases", SERVICE_KEY, "Teams/ApprovalGate", true)]
	[InlineData("releases", SERVICE_KEY, "Http/Request", false)]
	public async Task ATeamsConnection_IsForTheTeamsStepsOnly(string connectionName, string? serviceKey, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(serviceKey);

		ConnectionDefinition connection = await ReadAsync(provider, connectionName).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	[Fact]
	public async Task AllowedSteps_CanNameAnotherStep()
	{
		using ServiceProvider provider = Register(serviceKey: null, ("Connections:releases:AllowedSteps:0", "Webhook/Send"));

		ConnectionDefinition connection = await ReadAsync(provider, "releases").ConfigureAwait(true);

		Assert.True(connection.AllowsStep("Webhook/Send"));
	}

	[Fact]
	public void AddTeamsSteps_Twice_RegistersOneTesterAndOneRateLimitParserPerType()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		RecordingStepWorkerBuilder builder = new(services);
		builder.AddTeamsSteps();
		builder.AddTeamsSteps(SERVICE_KEY);
		services.AddConnections(configuration);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "teamsbot");
		Assert.DoesNotContain(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "teamswebhook");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "teamsbot");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "teamswebhook");
	}

	private static async Task<ConnectionDefinition> ReadAsync(ServiceProvider provider, string name)
	{
		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(name, TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(connection);
		return connection;
	}

	private static ServiceProvider Register(string? serviceKey, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new() { ["Connections:bot:Type"] = "teamsbot", ["Connections:releases:Type"] = "teamswebhook" };
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		new RecordingStepWorkerBuilder(services).AddTeamsSteps(serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
