// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Workflow.Steps.Testing;

using Microsoft.Extensions.Configuration;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>The registration: the marks of the steps and the options that are refused at the start.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformRegistrationTests
{
	[Fact]
	public async Task TheSteps_AreMarked()
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(30));

		IReadOnlyList<string> violations = await StepMarkRules.FindAsync(
			static builder => builder.AddTerraformSteps(), expectations: null, limit.Token).ConfigureAwait(true);

		Assert.Empty(violations);
	}

	[Theory]
	[InlineData("relativeBinary")]
	[InlineData("relativeRoot")]
	[InlineData("relativePlans")]
	[InlineData("noDirectory")]
	[InlineData("badName")]
	[InlineData("literalSecret")]
	[InlineData("zeroTimeout")]
	[InlineData("zeroGrace")]
	[InlineData("zeroRetention")]
	[InlineData("zeroJson")]
	[InlineData("zeroOutput")]
	public void OptionsThatCannotBeUsed_FailTheStart(string problem)
	{
		using TerraformStepsHost host = new((options, _) =>
		{
			TerraformWorkspaceOptions workspace = options.Workspaces["network"];
			switch (problem)
			{
				case "relativeBinary": options.BinaryPath = "tofu"; break;
				case "relativeRoot": options.WorkspaceRoot = "configurations"; break;
				case "relativePlans": options.PlanDirectory = "plans"; break;
				case "noDirectory": workspace.Directory = " "; break;
				case "badName": workspace.SecretVariables["a b"] = "secret:env:X"; break;
				case "literalSecret": workspace.SecretVariables["plain"] = "clear text"; break;
				case "zeroTimeout": options.Timeout = TimeSpan.Zero; break;
				case "zeroGrace": options.ApplyStopGracePeriod = TimeSpan.Zero; break;
				case "zeroRetention": options.PlanRetention = TimeSpan.Zero; break;
				case "zeroJson": options.MaxPlanJsonBytes = 0; break;
				default: options.MaxOutputLength = 0; break;
			}
		});

		_ = Assert.Throws<OptionsValidationException>(
			() => host.Services.GetRequiredService<IOptionsMonitor<TerraformStepOptions>>().CurrentValue);
	}

	[Fact]
	public void WithoutTheConnectionServices_TheStartCheckFails()
	{
		ServiceCollection services = [];
		_ = services.AddWorkflowWorker(static builder => builder.AddTerraformSteps());
		using ServiceProvider provider = services.BuildServiceProvider();

		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(
			() => provider.GetRequiredService<IStartupValidator>().Validate());

		Assert.Contains("AddConnections", failure.Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task AServiceKey_HasItsOwnOptions()
	{
		using TerraformStepsHost host = new(serviceKey: "prod");

		_ = await host.PlanAsync();

		Assert.NotEmpty(host.Started);
	}
}
