// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Slack;

/// <summary>Tests of <c>AddSlackSteps</c>: keyed and unkeyed registration, the check when the host starts and the guarded connection type.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SlackStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddSlackSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<ISlackSteps>());
		Assert.Null(provider.GetKeyedService<ISlackSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddSlackSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<ISlackSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<ISlackSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddSlackSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddSlackSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		new RecordingStepWorkerBuilder(services).AddSlackSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	// With a service key the approval gate still calls under the unprefixed name.
	[Theory]
	[InlineData(null, "Slack/PostMessage", true)]
	[InlineData(null, "Slack/ApprovalGate", true)]
	[InlineData(null, "Http/Request", false)]
	[InlineData(null, "tenant-a/Slack/PostMessage", false)]
	[InlineData(SERVICE_KEY, "tenant-a/Slack/PostMessage", true)]
	[InlineData(SERVICE_KEY, "Slack/ApprovalGate", true)]
	[InlineData(SERVICE_KEY, "tenant-b/Slack/PostMessage", false)]
	[InlineData(SERVICE_KEY, "Http/Request", false)]
	public async Task ASlackConnection_IsForTheSlackStepsOnly(string? serviceKey, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(serviceKey);

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	[Fact]
	public async Task AllowedSteps_CanNameAnotherStep()
	{
		using ServiceProvider provider = Register(serviceKey: null, ("Connections:slack:AllowedSteps:0", "Http/Request"));

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.True(connection.AllowsStep("Http/Request"));
	}

	[Fact]
	public void AddSlackSteps_Twice_RegistersOneTesterAndOneRateLimitParser()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		RecordingStepWorkerBuilder builder = new(services);
		builder.AddSlackSteps();
		builder.AddSlackSteps(SERVICE_KEY);
		services.AddConnections(configuration);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "slack");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "slack");
	}

	private static async Task<ConnectionDefinition> ReadAsync(ServiceProvider provider)
	{
		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync("slack", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(connection);
		return connection;
	}

	private static ServiceProvider Register(string? serviceKey, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new() { ["Connections:slack:Type"] = "slack" };
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		new RecordingStepWorkerBuilder(services).AddSlackSteps(serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
