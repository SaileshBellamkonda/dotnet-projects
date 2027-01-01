// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.OpsRotaPlus.ApiClientCli;

/// <summary>The commands against the real API.</summary>
[Trait("Category", "Docker")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CliApiTests
{
	[Fact]
	public async Task TheCommands_ShowTheRota_AndTakeAnAlertFromOpenToResolved()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(TestContext.Current.CancellationToken);
		if (!engine.IsAvailable)
		{
			Assert.Skip(engine.Reason ?? "No Docker engine is reachable.");
		}

		await using ApiFixture host = await ApiFixture.StartAsync(TestContext.Current.CancellationToken);

		(int code, string output) = await RunAsync(host, ApiFixture.TOKEN, "oncall");
		Assert.Equal(0, code);
		Assert.Contains("Platform on call: Asha Rao", output, StringComparison.Ordinal);

		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "open", "platform", "disk-full", "High", "Disk almost full");
		Assert.Equal(0, code);
		string id = Regex.Match(output, "[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}").Value;

		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "alerts");
		Assert.Contains($"{id}  High  Open  disk-full  Disk almost full", output, StringComparison.Ordinal);

		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "ack", id);
		Assert.Equal(0, code);
		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "alerts");
		Assert.Contains("Acknowledged", output, StringComparison.Ordinal);

		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "resolve", id);
		Assert.Equal(0, code);
		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "alerts");
		Assert.Contains("No alert is open.", output, StringComparison.Ordinal);

		(code, output) = await RunAsync(host, ApiFixture.TOKEN, "ack", Guid.NewGuid().ToString());
		Assert.Equal(1, code);
		Assert.Contains("404", output, StringComparison.Ordinal);

		(code, output) = await RunAsync(host, "another-token", "oncall");
		Assert.Equal(1, code);
		Assert.Contains("401", output, StringComparison.Ordinal);
	}

	// Both streams in one, as a terminal shows them.
	private static async Task<(int Code, string Output)> RunAsync(ApiFixture host, string token, params string[] args)
	{
		using StringWriter output = new(CultureInfo.InvariantCulture);
		int code = await Cli.RunAsync(args, host.Url, token, output, output, TestContext.Current.CancellationToken);
		return (code, output.ToString());
	}
}
