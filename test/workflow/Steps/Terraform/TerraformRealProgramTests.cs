// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>
/// Plan, apply and output with a real program, named by <c>GB_TEST_TOFU_PATH</c>. The configuration uses the built-in <c>terraform_data</c> resource
/// only, so that nothing is downloaded.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformRealProgramTests
{
	private const string VARIABLE = "GB_TEST_TOFU_PATH";

	private const string CONFIGURATION = """
		variable "name" { type = string }
		variable "api_token" {
			type      = string
			sensitive = true
		}
		resource "terraform_data" "one" { input = var.name }
		output "name" { value = terraform_data.one.output }
		output "token" {
			value     = var.api_token
			sensitive = true
		}

		""";

	[Fact]
	public async Task PlanApplyAndOutput_WithARealProgram()
	{
		string? program = Environment.GetEnvironmentVariable(VARIABLE);
		Assert.SkipWhen(string.IsNullOrWhiteSpace(program), $"{VARIABLE} is not set to a terraform or tofu program.");
		using TerraformStepsHost host = new(
			(options, self) =>
			{
				File.WriteAllText(Path.Join(self.Workspace, "main.tf"), CONFIGURATION);
				options.BinaryPath = program!;
				options.InheritedEnvironment.Add("PATH");
				options.InheritedEnvironment.Add("HOME");
			},
			realProcess: true);

		TerraformPlanResultV1 plan = await host.PlanAsync(new TerraformPlanRequestV1("network", TerraformStepsHost.Arguments(("name", "real"))));
		TerraformApplyResultV1 applied = await host.ApplyAsync(plan);
		TerraformOutputResultV1 outputs = await host.OutputAsync();

		Assert.True(plan.HasChanges);
		Assert.Equal("terraform_data.one", Assert.Single(plan.Resources).Address);
		Assert.DoesNotContain(TerraformStepsHost.TOKEN, applied.Output, StringComparison.Ordinal);
		Assert.Equal(["name"], outputs.Outputs.Keys);
		Assert.Equal("real", outputs.Outputs["name"].GetString());
		Assert.Empty(host.PlanFiles());
	}
}
