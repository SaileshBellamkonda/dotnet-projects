// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.GitLab;

/// <summary>Covers the registration of the GitLab steps and the guard of the <c>gitlab</c> connection type.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class GitLabStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddGitLabSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<IGitLabSteps>());
		Assert.Null(provider.GetKeyedService<IGitLabSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddGitLabSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IGitLabSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IGitLabSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddGitLabSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void AddGitLabSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		new RecordingStepWorkerBuilder(services).AddGitLabSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "GitLab/CreateIssue", true)]
	[InlineData(null, "Http/Request", false)]
	[InlineData(null, "Connections/Test", false)]
	[InlineData(null, "tenant-a/GitLab/CreateIssue", false)]
	[InlineData(SERVICE_KEY, "tenant-a/GitLab/CreateIssue", true)]
	[InlineData(SERVICE_KEY, "GitLab/CreateIssue", false)]
	[InlineData(SERVICE_KEY, "tenant-b/GitLab/CreateIssue", false)]
	public async Task AGitLabConnection_IsForTheGitLabStepsOnly(string? serviceKey, string stepName, bool allowed)
	{
		using ServiceProvider provider = Register(serviceKey);

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.Equal(allowed, connection.AllowsStep(stepName));
	}

	[Fact]
	public async Task AllowedSteps_CanNameAnotherStep()
	{
		using ServiceProvider provider = Register(serviceKey: null, ("Connections:gitlab:AllowedSteps:0", "Http/Request"));

		ConnectionDefinition connection = await ReadAsync(provider).ConfigureAwait(true);

		Assert.True(connection.AllowsStep("Http/Request"));
	}

	[Fact]
	public void AddGitLabSteps_Twice_RegistersOneTesterAndOneRateLimitParser()
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		RecordingStepWorkerBuilder builder = new(services);
		builder.AddGitLabSteps();
		builder.AddGitLabSteps(SERVICE_KEY);
		services.AddConnections(configuration);
		using ServiceProvider provider = services.BuildServiceProvider();

		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "gitlab");
		Assert.Single(provider.GetServices<IRateLimitHintParser>(), static parser => parser.ConnectionType == "gitlab");
	}

	private static async Task<ConnectionDefinition> ReadAsync(ServiceProvider provider)
	{
		ConnectionDefinition? connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync("gitlab", TestContext.Current.CancellationToken).ConfigureAwait(true);
		Assert.NotNull(connection);
		return connection;
	}

	private static ServiceProvider Register(string? serviceKey, params (string Key, string Value)[] settings)
	{
		Dictionary<string, string?> values = new() { ["Connections:gitlab:Type"] = "gitlab" };
		foreach ((string key, string value) in settings)
		{
			values[key] = value;
		}

		IConfigurationRoot configuration = new ConfigurationBuilder().AddInMemoryCollection(values).Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		new RecordingStepWorkerBuilder(services).AddGitLabSteps(serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
