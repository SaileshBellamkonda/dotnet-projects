// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.ApiClientCli;

/// <summary>What the command line refuses before it calls anything.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CliSettingsTests
{
	[Theory]
	[InlineData(null, "a-token", "oncall", "Sample__Url")]
	[InlineData("https://rota.example.invalid", null, "oncall", "Sample__Token")]
	[InlineData("http://rota.example.invalid", "a-token", "oncall", "https")]
	[InlineData("https://rota.example.invalid", "a-token", "nonsense", "Usage")]
	[InlineData("https://rota.example.invalid", "a-token", "ack not-an-id", "Usage")]
	public async Task AWrongSettingOrCommand_IsExplained_AndNothingIsSent(string? host, string? token, string command, string named)
	{
		ArgumentNullException.ThrowIfNull(command);
		using StringWriter output = new(CultureInfo.InvariantCulture);
		using StringWriter error = new(CultureInfo.InvariantCulture);

		int exitCode = await Cli.RunAsync(command.Split(' '), host, token, output, error, TestContext.Current.CancellationToken);

		Assert.Equal(2, exitCode);
		Assert.Contains(named, error.ToString(), StringComparison.Ordinal);
		Assert.DoesNotContain("a-token", error.ToString(), StringComparison.Ordinal);
	}
}
