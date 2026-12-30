// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>Outputs, with the JSON form of <c>output -json</c>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformOutputTests
{
	[Fact]
	public async Task Output_LeavesSensitiveOutputsOut_AndReplacesSecrets()
	{
		using TerraformStepsHost host = new()
		{
			OutputJson = $$$"""
				{"url":{"sensitive":false,"type":"string","value":"https://{{{TerraformStepsHost.TOKEN}}}@host"},
				"deep":{"sensitive":false,"value":{"{{{TerraformStepsHost.TOKEN}}}":["{{{TerraformStepsHost.TOKEN}}}",2,true,null]}},
				"password":{"sensitive":true,"value":"state-password"}}
				""",
		};

		TerraformOutputResultV1 result = await host.OutputAsync();

		Assert.False(result.Truncated);
		Assert.Equal(["url", "deep"], result.Outputs.Keys);
		string text = JsonSerializer.Serialize(result);
		Assert.DoesNotContain("state-password", text, StringComparison.Ordinal);
		Assert.DoesNotContain(TerraformStepsHost.TOKEN, text, StringComparison.Ordinal);
		Assert.Equal("https://[redacted]@host", result.Outputs["url"].GetString());
		Assert.Equal(["init", "output"], host.Commands);
	}

	[Fact]
	public async Task Output_LeavesOutWhatPassesTheCap()
	{
		using TerraformStepsHost host = new(static (options, _) => options.MaxOutputLength = 20)
		{
			OutputJson = """{"a":{"sensitive":false,"value":"short"},"b":{"sensitive":false,"value":"a much longer value than the cap"}}""",
		};

		TerraformOutputResultV1 result = await host.OutputAsync();

		Assert.True(result.Truncated);
		Assert.Equal(["a"], result.Outputs.Keys);
	}

	[Theory]
	[InlineData("nonsense")]
	[InlineData("[1]")]
	[InlineData("""{"a":5}""")]
	public async Task Output_ThatCannotBeRead_Fails(string json)
	{
		using TerraformStepsHost host = new() { OutputJson = json };

		_ = await Assert.ThrowsAsync<StepFailureException>(host.OutputAsync);
	}
}
