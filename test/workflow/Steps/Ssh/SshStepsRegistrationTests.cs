// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Ssh;

/// <summary>
/// Tests of <c>AddSshSteps</c>: whether it registers keyed or unkeyed services, and which options instance each one reads.
/// </summary>
/// <remarks>Only the expected options instance is valid, so a service that reads another one cannot be built.</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SshStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	/// <summary>Verifies that without a service key the services are unkeyed and read the default options.</summary>
	/// <param name="serviceKey">No service key, or a blank one.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	public void AddSshSteps_WithoutAServiceKey_RegistersUnkeyedServicesThatReadTheDefaultOptions(string? serviceKey)
	{
		// Arrange
		using ServiceProvider provider = Register(serviceKey, Options.DefaultName);

		// Act and Assert
		Assert.NotNull(provider.GetRequiredService<ISshSteps>());
		Assert.NotNull(provider.GetRequiredService<ISftpSteps>());
		Assert.Null(provider.GetKeyedService<ISshSteps>(SERVICE_KEY));
		Assert.Null(provider.GetKeyedService<ISftpSteps>(SERVICE_KEY));
	}

	/// <summary>Verifies that with a service key the services are keyed and read the options of that name.</summary>
	[Fact]
	public void AddSshSteps_WithAServiceKey_RegistersKeyedServicesThatReadTheNamedOptions()
	{
		// Arrange
		using ServiceProvider provider = Register(SERVICE_KEY, SERVICE_KEY);

		// Act and Assert
		Assert.NotNull(provider.GetRequiredKeyedService<ISshSteps>(SERVICE_KEY));
		Assert.NotNull(provider.GetRequiredKeyedService<ISftpSteps>(SERVICE_KEY));
		Assert.Null(provider.GetService<ISshSteps>());
		Assert.Null(provider.GetService<ISftpSteps>());
	}

	private static ServiceProvider Register(string? serviceKey, string optionsName)
	{
		ServiceCollection services = [];
		services.Configure<SshOptions>(optionsName, static options => options.Username = "user");
		new RecordingStepWorkerBuilder(services).AddSshSteps(serviceKey);
		return services.BuildServiceProvider();
	}
}
