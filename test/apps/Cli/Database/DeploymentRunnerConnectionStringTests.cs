// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Tests of what the runner reports for a connection string that cannot be read. No server is needed.
/// </summary>
public sealed class DeploymentRunnerConnectionStringTests
{
	// A password with a ';' that is not quoted ends early, and Npgsql names the rest as an unknown keyword in its message.
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task GetStatusAsync_UnreadableConnectionString_DoesNotReportPartOfItAsync()
	{
		DeploymentRunner runner = new(new EmbeddedScriptSource(), "Host=localhost;Password=first;tail-of-password-9d2=x");

		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => runner.GetStatusAsync([], TestContext.Current.CancellationToken));

		Assert.DoesNotContain("tail-of-password-9d2", exception.ToString(), StringComparison.OrdinalIgnoreCase);
		Assert.DoesNotContain("first", exception.Message, StringComparison.OrdinalIgnoreCase);
	}
}
