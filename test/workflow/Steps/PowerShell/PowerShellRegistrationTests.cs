// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.PowerShell;

/// <summary>The registration: the marks of the step, the guard of the connection types and the options that are refused at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PowerShellRegistrationTests
{
	[Fact]
	public async Task TheStep_MarksItsConnectionAndSecrets()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));
		StepMarkExpectations expectations = new() { Connections = ["PowerShell/Invoke@V1:request.target"] };

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddPowerShellSteps(), expectations, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	[Theory]
	[InlineData("linux")]
	[InlineData("windows")]
	public async Task AnotherStep_IsRefusedTheConnection(string name)
	{
		using PowerShellStepsHost host = new();

		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync(name, TestContext.Current.CancellationToken))!;

		Assert.True(connection.AllowsStep("PowerShell/Invoke"));
		Assert.False(connection.AllowsStep("Http/Send"));
		Assert.False(connection.AllowsStep(null));
	}

	[Fact]
	public async Task TheServiceKey_IsPartOfTheOwningPrefix()
	{
		using PowerShellStepsHost host = new(serviceKey: "ops");

		ConnectionDefinition connection = (await host.Services.GetRequiredService<IConnectionSource>()
			.GetAsync("linux", TestContext.Current.CancellationToken))!;

		Assert.True(connection.AllowsStep("ops/PowerShell/Invoke"));
		Assert.False(connection.AllowsStep("PowerShell/Invoke"));
		_ = await host.InvokeAsync(new PowerShellInvokeRequestV1("say", Target: "linux"));
		Assert.Single(host.Started);
	}

	public static TheoryData<string> BadOptions() => new()
	{
		"relativePwsh", "relativeRoot", "noFile", "badName", "secretAlsoDeclared", "literalSecret", "zeroTimeout", "maxBelowDefault", "zeroOutput",
	};

	[Theory]
	[MemberData(nameof(BadOptions))]
	public void OptionsThatCannotBeUsed_FailTheStart(string problem)
	{
		void Configure(PowerShellStepOptions options)
		{
			PowerShellScriptOptions script = new() { File = "a.ps1" };
			options.Scripts["a"] = script;
			switch (problem)
			{
				case "relativePwsh": options.PwshPath = "pwsh"; break;
				case "relativeRoot": options.ScriptRoot = "scripts"; break;
				case "noFile": script.File = " "; break;
				case "badName": script.Parameters.Add("a b"); break;
				case "secretAlsoDeclared":
					script.Parameters.Add("Token");
					script.SecretParameters["token"] = "secret:env:T";
					break;
				case "literalSecret": script.SecretParameters["Token"] = "clear text"; break;
				case "zeroTimeout": options.DefaultTimeout = TimeSpan.Zero; break;
				case "maxBelowDefault": options.MaxTimeout = TimeSpan.FromSeconds(1); break;
				default: options.MaxOutputLength = 0; break;
			}
		}

		ServiceCollection services = new();
		IConfiguration configuration = new ConfigurationBuilder().Build();
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddPowerShellSteps());
		_ = services.Configure<PowerShellStepOptions>(Microsoft.Extensions.Options.Options.DefaultName, Configure);
		using ServiceProvider provider = services.BuildServiceProvider();

		_ = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptionsMonitor<PowerShellStepOptions>>().CurrentValue);
	}

	[Fact]
	public void WithoutTheConnectionServices_TheStartCheckFails()
	{
		ServiceCollection services = new();
		_ = services.AddWorkflowWorker(static builder => builder.AddPowerShellSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public void TwoRegistrations_AddOneTesterForEachType()
	{
		ServiceCollection services = new();
		IConfiguration configuration = new ConfigurationBuilder().Build();
		_ = services.AddSingleton(configuration);
		_ = services.AddConnections(configuration);
		_ = services.AddWorkflowWorker(static builder => builder.AddPowerShellSteps().AddPowerShellSteps("ops"));
		using ServiceProvider provider = services.BuildServiceProvider();

		IEnumerable<string> types = provider.GetServices<IConnectionTester>().Select(static tester => tester.Type);

		Assert.Equal(["pssh", "winrm"], types.Where(static type => type is "pssh" or "winrm").Order());
	}
}
