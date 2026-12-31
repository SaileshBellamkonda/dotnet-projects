// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

namespace GoldBull.Workflow.Steps.Container;

/// <summary>The registration: the marks and the options that are refused at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerRegistrationTests
{
	[Fact]
	public async Task TheSteps_AreMarked()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddContainerSteps(), expectations: null, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	[Theory]
	[InlineData("tcp://engine.example.com:2375")]
	[InlineData("http://10.0.0.5:2375")]
	[InlineData("ftp://localhost")]
	[InlineData("https://engine.example.com:2376")]
	[InlineData("https://127.0.0.1:2376")]
	public void AnEndpointWithoutProtection_FailsTheStart(string endpoint)
		=> Rejected(options => options.Endpoint = new Uri(endpoint));

	[Theory]
	[InlineData("image")]
	[InlineData("variable")]
	[InlineData("value")]
	[InlineData("memory")]
	[InlineData("timeout")]
	[InlineData("logs")]
	public void OptionsThatCannotBeUsed_FailTheStart(string problem)
		=> Rejected(options =>
		{
			switch (problem)
			{
				case "image": options.AllowedImages.Add(new ContainerImageOptions { Image = "alpine" }); break;
				case "variable": options.AllowedImages[0].SecretEnvironment["A B"] = "secret:config:Keys:Token"; break;
				case "value": options.AllowedImages[0].SecretEnvironment["A"] = "plain"; break;
				case "memory": options.MemoryLimitBytes = 0; break;
				case "timeout": options.DefaultTimeout = TimeSpan.FromHours(2); break;
				default: options.MaxLogLength = 0; break;
			}
		});

	[Fact]
	public void TheDefaultEngine_IsOpened_WithoutACall()
	{
		using ContainerStepsHost registered = new(engine: true);
		FakeCli cli = new();
		using ContainerStepsHost recorded = new(engines: new ContainerEngines { Runtime = variables => DockerRuntime.Create(cli, variables) });
		Uri address = new("tcp://127.0.0.1:1");

		using IContainerEngine opened = registered.Services.GetRequiredService<ContainerEngines>().Open(address);
		using IContainerEngine probed = recorded.Services.GetRequiredService<ContainerEngines>().Open(address);

		_ = Assert.IsType<DockerContainerEngine>(opened);
		_ = Assert.IsType<DockerContainerEngine>(probed);
		Assert.Empty(cli.Commands);
	}

	[Fact]
	public void WithoutTheConnectionServices_TheStartCheckFails()
	{
		ServiceCollection services = [];
		_ = services.AddWorkflowWorker(static builder => builder.AddContainerSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	private static void Rejected(Action<ContainerStepOptions> configure)
	{
		using ContainerStepsHost host = new(configure);

		_ = Assert.Throws<OptionsValidationException>(() => host.Services.GetRequiredService<IOptionsMonitor<ContainerStepOptions>>().CurrentValue);
	}

	[Theory]
	[InlineData("tcp://engine.example.com:2375")]
	[InlineData("https://127.0.0.1:2376")]
	[InlineData("ssh://user@host")]
	public void AnEndpointTheClientFindsItself_IsJudgedToo(string found)
	{
		ContainerEngines engines = new() { Discover = () => new Uri(found) };

		_ = Assert.Throws<StepFailureException>(() => engines.Open(null));
	}
}
