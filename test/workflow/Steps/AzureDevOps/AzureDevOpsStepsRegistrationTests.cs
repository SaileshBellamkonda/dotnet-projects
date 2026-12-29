// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.AzureDevOps;

/// <summary>Covers the registration of the AzureDevOps steps and the guard of the <c>azuredevops</c> connection type.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureDevOpsStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddAzureDevOpsSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<IAzureDevOpsSteps>());
		Assert.Null(provider.GetKeyedService<IAzureDevOpsSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddAzureDevOpsSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IAzureDevOpsSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IAzureDevOpsSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddAzureDevOpsSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddAzureDevOpsSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		new RecordingStepWorkerBuilder(services).AddAzureDevOpsSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "AzureDevOps/CreateWorkItem", true)]
	[InlineData(null, "Http/Request", false)]
	[InlineData(null, "Connections/Test", false)]
	[InlineData(null, "tenant-a/AzureDevOps/CreateWorkItem", false)]
	[InlineData(SERVICE_KEY, "tenant-a/AzureDevOps/CreateWorkItem", true)]
	[InlineData(SERVICE_KEY, "AzureDevOps/CreateWorkItem", false)]
	[InlineData(SERVICE_KEY, "tenant-b/AzureDevOps/CreateWorkItem", false)]
	public async Task AAzureDevOpsConnection_IsForTheAzureDevOpsStepsOnly(string? serviceKey, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(serviceKey);

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	[Fact]
	public async Task AllowedSteps_CanNameAnotherStep()
	{
		using ServiceProvider provider = Register(serviceKey: null, ("Connections:azuredevops:AllowedSteps:0", "Http/Request"));

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.True(connection.AllowsStep("Http/Request"));
	}

	[Fact]
	public void AddAzureDevOpsSteps_Twice_RegistersOneTesterAndOneRateLimitParser()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		RecordingStepWorkerBuilder builder = new(services);
		builder.AddAzureDevOpsSteps();
		builder.AddAzureDevOpsSteps(SERVICE_KEY);
		services.AddConnections(configuration);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "azuredevops");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "azuredevops");
	}

	private static async Task<ConnectionDefinition> ReadAsync(ServiceProvider provider)
	{
		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync("azuredevops", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(connection);
		return connection;
	}

	private static ServiceProvider Register(string? serviceKey, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new() { ["Connections:azuredevops:Type"] = "azuredevops" };
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		new RecordingStepWorkerBuilder(services).AddAzureDevOpsSteps(serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
