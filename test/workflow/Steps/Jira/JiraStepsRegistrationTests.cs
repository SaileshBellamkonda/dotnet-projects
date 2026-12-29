// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Jira;

/// <summary>Covers the registration of the Jira and service desk steps and the guard of the <c>jira</c> connection type.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class JiraStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddJiraSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(static (builder, key) => builder.AddJiraSteps(key), serviceKey);

		Assert.NotNull(provider.GetRequiredService<IJiraSteps>());
		Assert.Null(provider.GetKeyedService<IJiraSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IJiraServiceDeskSteps>());
	}

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddJiraServiceDeskSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(static (builder, key) => builder.AddJiraServiceDeskSteps(key), serviceKey);

		Assert.NotNull(provider.GetRequiredService<IJiraServiceDeskSteps>());
		Assert.Null(provider.GetKeyedService<IJiraServiceDeskSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IJiraSteps>());
	}

	[Fact]
	public void AddJiraSteps_WithAServiceKey_RegistersKeyedServices()
	{
		using ServiceProvider provider = Register(static (builder, key) => builder.AddJiraSteps(key).AddJiraServiceDeskSteps(key), SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IJiraSteps>(SERVICE_KEY));
		Assert.NotNull(provider.GetRequiredKeyedService<IJiraServiceDeskSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IJiraSteps>());
		Assert.Null(provider.GetService<IJiraServiceDeskSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddJiraSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(static (builder, key) => builder.AddJiraSteps(key).AddJiraServiceDeskSteps(key), serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void EitherRegistration_WithoutTheConnectionServices_FailsAtStart(bool serviceDesk)
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		RecordingStepWorkerBuilder builder = new(services);
		_ = serviceDesk ? builder.AddJiraServiceDeskSteps() : builder.AddJiraSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "Jira/CreateIssue", true)]
	[InlineData(null, "JiraServiceDesk/CreateRequest", true)]
	[InlineData(null, "Http/Request", false)]
	[InlineData(null, "Connections/Test", false)]
	[InlineData(null, "tenant-a/Jira/CreateIssue", false)]
	[InlineData(SERVICE_KEY, "tenant-a/Jira/CreateIssue", true)]
	[InlineData(SERVICE_KEY, "tenant-a/JiraServiceDesk/CreateRequest", true)]
	[InlineData(SERVICE_KEY, "Jira/CreateIssue", false)]
	[InlineData(SERVICE_KEY, "tenant-b/Jira/CreateIssue", false)]
	public async Task AJiraConnection_IsForTheJiraStepsOnly(string? serviceKey, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(static (builder, key) => builder.AddJiraSteps(key).AddJiraServiceDeskSteps(key), serviceKey);

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	// A host that registers only the issue steps does not open the connection to the service desk step names.
	[Theory]
	[InlineData(false, "Jira/CreateIssue", true)]
	[InlineData(false, "JiraServiceDesk/CreateRequest", false)]
	[InlineData(true, "JiraServiceDesk/CreateRequest", true)]
	[InlineData(true, "Jira/CreateIssue", false)]
	public async Task OneRegistration_AdmitsItsOwnStepsOnly(bool serviceDesk, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(
			(builder, key) => serviceDesk ? builder.AddJiraServiceDeskSteps(key) : builder.AddJiraSteps(key), serviceKey: null);

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	[Fact]
	public async Task AllowedSteps_CanNameAnotherStep()
	{
		using ServiceProvider provider = Register(
			static (builder, key) => builder.AddJiraSteps(key), serviceKey: null, ("Connections:jira:AllowedSteps:0", "Http/Request"));

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.True(connection.AllowsStep("Http/Request"));
	}

	[Fact]
	public void EveryRegistration_SharesOneTesterAndOneRateLimitParser()
	{
		using ServiceProvider provider = Register(
			static (builder, key) => builder.AddJiraSteps(key).AddJiraServiceDeskSteps(key).AddJiraSteps().AddJiraServiceDeskSteps(),
			SERVICE_KEY);

		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "jira");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "jira");
	}

	private static async Task<ConnectionDefinition> ReadAsync(ServiceProvider provider)
	{
		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync("jira", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(connection);
		return connection;
	}

	private static ServiceProvider Register(
		Func<IWorkflowWorkerBuilder, string?, IWorkflowWorkerBuilder> register, string? serviceKey, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new() { ["Connections:jira:Type"] = "jira" };
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		_ = register(new RecordingStepWorkerBuilder(services), serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
