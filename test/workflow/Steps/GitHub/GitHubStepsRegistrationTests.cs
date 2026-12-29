// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.GitHub;

/// <summary>Covers the registration of the GitHub steps and the guard of the <c>github</c> connection type.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitHubStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddGitHubSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<IGitHubSteps>());
		Assert.Null(provider.GetKeyedService<IGitHubSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddGitHubSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IGitHubSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IGitHubSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddGitHubSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddGitHubSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		new RecordingStepWorkerBuilder(services).AddGitHubSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "GitHub/CreateIssue", true)]
	[InlineData(null, "Http/Request", false)]
	[InlineData(null, "Connections/Test", false)]
	[InlineData(null, "tenant-a/GitHub/CreateIssue", false)]
	[InlineData(SERVICE_KEY, "tenant-a/GitHub/CreateIssue", true)]
	[InlineData(SERVICE_KEY, "GitHub/CreateIssue", false)]
	[InlineData(SERVICE_KEY, "tenant-b/GitHub/CreateIssue", false)]
	public async Task AGitHubConnection_IsForTheGitHubStepsOnly(string? serviceKey, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(serviceKey);

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	[Fact]
	public async Task AllowedSteps_CanNameAnotherStep()
	{
		using ServiceProvider provider = Register(serviceKey: null, ("Connections:github:AllowedSteps:0", "Http/Request"));

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.True(connection.AllowsStep("Http/Request"));
	}

	[Fact]
	public void AddGitHubSteps_Twice_RegistersOneTesterAndOneRateLimitParser()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		RecordingStepWorkerBuilder builder = new(services);
		builder.AddGitHubSteps();
		builder.AddGitHubSteps(SERVICE_KEY);
		services.AddConnections(configuration);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "github");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "github");
	}

	private static async Task<ConnectionDefinition> ReadAsync(ServiceProvider provider)
	{
		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync("github", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(connection);
		return connection;
	}

	private static ServiceProvider Register(string? serviceKey, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new() { ["Connections:github:Type"] = "github" };
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		new RecordingStepWorkerBuilder(services).AddGitHubSteps(serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
