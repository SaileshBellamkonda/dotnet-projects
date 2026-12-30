// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Container;

/// <summary>Everything that is refused is refused before the engine is called.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerRefusalTests
{
	private static async Task<string> RefusedAsync(ContainerStepsHost host, ContainerRunRequestV1 request)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(request)).ConfigureAwait(true);
		Assert.Empty(host.Engine.Calls);
		return failure.Message;
	}

	[Theory]
	[InlineData("registry.example.com/team/tool:1.3")]
	[InlineData("registry.example.com.evil.com/team/tool:1.2")]
	[InlineData("registry.example.com/team/tool")]
	[InlineData("")]
	public async Task AnImageThatIsNotListed_IsRefused(string image)
	{
		using ContainerStepsHost host = new();

		_ = await RefusedAsync(host, ContainerStepsHost.Request(image));
	}

	[Fact]
	public async Task AnEmptyList_RefusesEveryImage()
	{
		using ContainerStepsHost host = new(static options => options.AllowedImages.Clear());

		Assert.Contains("AllowedImages", await RefusedAsync(host, ContainerStepsHost.Request()), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	public async Task AMissingKey_IsRefused(string key)
	{
		using ContainerStepsHost host = new();

		_ = await RefusedAsync(host, ContainerStepsHost.Request(key: key));
		_ = await RefusedAsync(host, ContainerStepsHost.Request(key: new string('k', 300)));
	}

	[Theory]
	[InlineData("API_TOKEN", "mine")]
	[InlineData("BAD=NAME", "x")]
	[InlineData("1X", "x")]
	[InlineData("OK", "a\0b")]
	public async Task AnEnvironmentEntryThatCannotBePassed_IsRefused(string name, string value)
	{
		using ContainerStepsHost host = new();

		string message = await RefusedAsync(host, ContainerStepsHost.Request() with { Environment = new Dictionary<string, string> { [name] = value } });

		Assert.DoesNotContain("mine", message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(7200)]
	public async Task ATimeThatIsNotAllowed_IsRefused(int seconds)
	{
		using ContainerStepsHost host = new();

		_ = await RefusedAsync(host, ContainerStepsHost.Request() with { Timeout = TimeSpan.FromSeconds(seconds) });
	}

	[Fact]
	public async Task ACommandWithoutText_IsRefused()
	{
		using ContainerStepsHost host = new();

		_ = await RefusedAsync(host, ContainerStepsHost.Request() with { Command = ["sh", null!] });
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task AnImageWithASecret_TakesNoCommandAndNoEnvironment_UnlessTheHostSaysSo(bool command)
	{
		// Either could make the image print the secret in a form that no redaction finds
		using ContainerStepsHost host = new(static options => options.AllowedImages[0].AllowRequestInput = false);
		ContainerRunRequestV1 request = command
			? ContainerStepsHost.Request() with { Command = ["sh", "-c", "echo $API_TOKEN | base64"] }
			: ContainerStepsHost.Request() with { Environment = new Dictionary<string, string> { ["BASH_ENV"] = "$(id)" } };

		Assert.Contains("AllowRequestInput", await RefusedAsync(host, request), StringComparison.Ordinal);
		Assert.Equal(0, (await host.RunAsync()).ExitCode);
	}
}
