// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Connections;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>Tests of <c>AddFtpSteps</c>: the step names, keyed and unkeyed registration, the defaults and the checks when the host starts.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FtpStepsRegistrationTests
{
	private const string SERVICE_KEY = "tenant-a";

	private static readonly string[] _names = ["CreateDirectory", "Delete", "Download", "Exists", "List", "Move", "Upload"];

	[Theory]
	[InlineData(null, "Ftp/")]
	[InlineData("   ", "Ftp/")]
	[InlineData(SERVICE_KEY, "tenant-a/Ftp/")]
	public void AddFtpSteps_AddsTheStepsUnderTheirNames(string? serviceKey, string prefix)
	{
		RecordingStepWorkerBuilder builder = new(new ServiceCollection());

		_ = builder.AddFtpSteps(serviceKey);

		Assert.Equal(_names.Select(name => prefix + name), builder.Steps.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void AddFtpSteps_UnkeyedAndKeyed_RegistersEachAndOneTester()
	{
		using ServiceProvider provider = Register(builder => builder.AddFtpSteps().AddFtpSteps(SERVICE_KEY));

		Assert.NotNull(provider.GetRequiredService<IFtpSteps>());
		Assert.NotNull(provider.GetRequiredKeyedService<IFtpSteps>(SERVICE_KEY));
		Assert.Single(provider.GetServices<IConnectionTester>(), static tester => tester.Type == "ftp");
		provider.GetRequiredService<IStartupValidator>().Validate();
	}

	[Fact]
	public void FtpStepOptions_Defaults_AreTheDocumentedOnes()
	{
		FtpStepOptions options = new();

		Assert.Empty(options.AllowedRoots);
		Assert.Equal(1_073_741_824L, options.MaxFileBytes);
		Assert.Equal(65_536, options.MaxInlineBytes);
		Assert.Equal(1_000, options.MaxListEntries);
		Assert.Equal(100_000, options.MaxListVisitedEntries);
		Assert.Equal(10_000, options.MaxDeleteEntries);
		Assert.False(options.AllowPlaintext);
	}

	[Theory]
	[InlineData("file")]
	[InlineData("inline")]
	[InlineData("list")]
	[InlineData("visited")]
	[InlineData("delete")]
	[InlineData("root")]
	public void AddFtpSteps_UnusableOptions_FailAtStart(string broken)
	{
		using ServiceProvider provider = Register(
			static builder => builder.AddFtpSteps(SERVICE_KEY),
			services => services.Configure<FtpStepOptions>(SERVICE_KEY, options =>
			{
				switch (broken)
				{
					case "file":
						options.MaxFileBytes = 0;
						break;
					case "inline":
						options.MaxInlineBytes = 0;
						break;
					case "list":
						options.MaxListEntries = 0;
						break;
					case "visited":
						options.MaxListVisitedEntries = 0;
						break;
					case "delete":
						options.MaxDeleteEntries = 0;
						break;
					default:
						options.AllowedRoots.Add("relative");
						break;
				}
			}));

		_ = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);
	}

	[Fact]
	public void AddFtpSteps_WithoutTheConnectionServices_FailsAtStart()
	{
		ServiceCollection services = new();
		_ = new RecordingStepWorkerBuilder(services).AddFtpSteps();
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(provider.GetRequiredService<IStartupValidator>().Validate);

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	private static ServiceProvider Register(Action<IWorkflowWorkerBuilder> register, Action<IServiceCollection>? configure = null)
	{
		ServiceCollection services = new();
		configure?.Invoke(services);
		register(new RecordingStepWorkerBuilder(services));
		IConfigurationRoot configuration = new ConfigurationBuilder().Build();
		_ = services.AddSingleton<IConfiguration>(configuration).AddConnections(configuration);
		return services.BuildServiceProvider();
	}
}
