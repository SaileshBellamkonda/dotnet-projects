// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Webhook;

/// <summary>Tests of <c>AddWebhookSteps</c>: keyed and unkeyed registration and the check when the host starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class WebhookStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null)]
	[InlineData("   ")]
	public void AddWebhookSteps_WithoutAServiceKey_RegistersAnUnkeyedService(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		Assert.NotNull(provider.GetRequiredService<IWebhookSteps>());
		Assert.Null(provider.GetKeyedService<IWebhookSteps>(SERVICE_KEY));
	}

	[Fact]
	public void AddWebhookSteps_WithAServiceKey_RegistersAKeyedService()
	{
		using ServiceProvider provider = Register(SERVICE_KEY);

		Assert.NotNull(provider.GetRequiredKeyedService<IWebhookSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<IWebhookSteps>());
	}

	// The connection services are added after the steps, which the start check accepts.
	[Theory]
	[InlineData(null)]
	[InlineData(SERVICE_KEY)]
	public void AddWebhookSteps_WithTheConnectionServices_PassesTheStartCheck(string? serviceKey)
	{
		using ServiceProvider provider = Register(serviceKey);

		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	// The secret reader alone reads a secret but gives no client of a connection.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public void AddWebhookSteps_WithoutTheConnectionServices_FailsAtStart(bool secretReader)
	{
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
		if (secretReader)
		{
			services.AddConnectionSecrets();
		}

		new RecordingStepWorkerBuilder(services).AddWebhookSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	private static ServiceProvider Register(string? serviceKey)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		ServiceCollection services = [];
		services.AddSingleton<IConfiguration>(configuration);
		new RecordingStepWorkerBuilder(services).AddWebhookSteps(serviceKey);
		services.AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
