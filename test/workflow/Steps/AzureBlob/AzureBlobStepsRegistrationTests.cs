// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.AzureBlob;

/// <summary>What the registration adds, and which options it refuses.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AzureBlobStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	[Theory]
	[InlineData(null, "")]
	[InlineData("   ", "")]
	[InlineData(SERVICE_KEY, "tenant-a/")]
	public void AddAzureBlobSteps_AddsTheStepsUnderTheirNames(string? serviceKey, string prefix)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		_ = builder.AddAzureBlobSteps(serviceKey);

		Assert.Equal(
			[$"{prefix}AzureBlob/Delete", $"{prefix}AzureBlob/Get", $"{prefix}AzureBlob/List", $"{prefix}AzureBlob/Put", $"{prefix}AzureBlob/SignedLink"],
			builder.Steps.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void AddAzureBlobSteps_RegistersNoHostedServiceAndOneTester()
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddAzureBlobSteps().AddAzureBlobSteps(SERVICE_KEY);

		Assert.DoesNotContain(services, static descriptor => descriptor.ServiceType == typeof(IHostedService));
		using ServiceProvider provider = Build(services);
		Assert.NotNull(provider.GetRequiredService<IAzureBlobSteps>());
		Assert.NotNull(provider.GetRequiredKeyedService<IAzureBlobSteps>(SERVICE_KEY));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "azure-storage");
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	// Section 10 of the step library page: a library with allow lists of its own guards its connection type.
	[Theory]
	[InlineData(null, "AzureBlob/")]
	[InlineData(SERVICE_KEY, "tenant-a/AzureBlob/")]
	public void AddAzureBlobSteps_GuardsTheConnectionTypeWithItsStepPrefix(string? serviceKey, string prefix)
	{
		ServiceCollection services = new();

		_ = new RecordingStepWorkerBuilder(services).AddAzureBlobSteps(serviceKey);

		using ServiceProvider provider = services.BuildServiceProvider();
		GuardedConnectionType guard = Assert.Single(provider.GetServices<GuardedConnectionType>(), static candidate => candidate.Type == "azure-storage");
		Assert.Equal([prefix], guard.OwnerStepPrefixes);
	}

	[Fact]
	public void AddAzureBlobSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddAzureBlobSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void AzureBlobStepOptions_ByDefault_AllowNothingAndHaveTheDocumentedLimits()
	{
		AzureBlobStepOptions options = new();

		Assert.Empty(options.AllowedDestinations);
		Assert.Empty(options.AllowedRoots);
		Assert.Equal((65_536, 1_073_741_824L, 1_000), (options.MaxInlineBytes, options.MaxFileBytes, options.MaxListEntries));
		Assert.Equal((TimeSpan.FromMinutes(15), TimeSpan.FromHours(1)), (options.DefaultLinkLifetime, options.MaxLinkLifetime));
		Assert.False(options.AllowWriteLinks);
		Assert.False(options.AllowPlaintext);
	}

	[Theory]
	[InlineData("MaxInlineBytes")]
	[InlineData("MaxFileBytes")]
	[InlineData("MaxListEntries")]
	[InlineData("DefaultLinkLifetime")]
	[InlineData("MaxLinkLifetime")]
	[InlineData("AllowedRoots")]
	public void AddAzureBlobSteps_UnusableOptions_FailsAtStart(string option)
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddAzureBlobSteps();
		_ = services.Configure<AzureBlobStepOptions>(options => Break(options, option));
		using ServiceProvider provider = Build(services);

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains(option, failure.Message, StringComparison.Ordinal);
	}

	private static void Break(AzureBlobStepOptions options, string option)
	{
		switch (option)
		{
			case "MaxInlineBytes":
				options.MaxInlineBytes = 0;
				break;
			case "MaxFileBytes":
				options.MaxFileBytes = 0;
				break;
			case "MaxListEntries":
				options.MaxListEntries = 1_001;
				break;
			case "DefaultLinkLifetime":
				options.DefaultLinkLifetime = TimeSpan.FromHours(2);
				break;
			case "MaxLinkLifetime":
				options.MaxLinkLifetime = TimeSpan.FromDays(8);
				break;
			default:
				options.AllowedRoots.Add("relative");
				break;
		}
	}

	private static ServiceProvider Build(ServiceCollection services)
	{
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		_ = services.AddSingleton<IConfiguration>(configuration).AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
