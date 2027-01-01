// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers the runner against a real process.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProcessCommandRunnerTests
{
	[Fact]
	public async Task RunAsync_ShouldReturnExitCodeTimeAndOutputSize()
	{
		ProcessCommandRunner runner = new();

		CommandResult result = await runner.RunAsync(["dotnet", "--version"], Path.GetTempPath(), TestContext.Current.CancellationToken);

		Assert.Equal(0, result.ExitCode);
		Assert.True(result.Elapsed > TimeSpan.Zero);
		Assert.True(result.OutputBytes > 0);
		Assert.Equal(1, result.OutputLines);
		Assert.False(string.IsNullOrWhiteSpace(result.FirstLine));
	}
}
