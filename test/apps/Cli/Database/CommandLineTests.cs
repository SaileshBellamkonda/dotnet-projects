// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Process tests of the command line that need no database server: the help and the usage errors (exit code 2), and a server
/// that cannot be reached (exit code 1). No output may repeat a part of a connection string that can be secret.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CommandLineTests
{
	private const string SECRET = "s3cret-9d2f";

	// Nothing listens on port 1.
	private const string UNREACHABLE = "Host=127.0.0.1;Port=1;Timeout=3;Username=deployer;Password=" + SECRET;

	[Theory]
	[InlineData("--help")]
	[InlineData("-h")]
	public async Task Help_PrintsTheCommandsAndTheConnectionAdviceAsync(string option)
	{
		ToolRun run = await ToolProcess.RunAsync(null, option);

		Assert.Equal(0, run.ExitCode);
		Assert.Empty(run.Error);
		foreach (string expected in new[] { "status", "plan", "apply", "--schema", "--path", "--connection", "--replay", "(replay)", "index-logs", "--dry-run", "verify-logs", "--public-key", "--published", ToolProcess.CONNECTION_VARIABLE, "process list" })
		{
			Assert.Contains(expected, run.Output, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData("", "missing command")]
	[InlineData("deploy", "unknown command")]
	[InlineData("status --verbose", "unknown option '--verbose'")]
	[InlineData("status --replay", "'--replay' belongs to plan and apply")]
	[InlineData("apply --dry-run", "'--dry-run' belongs to index-logs")]
	[InlineData("index-logs --schema logging", "'--schema' does not belong to index-logs")]
	[InlineData("index-logs --replay", "'--replay' does not belong to index-logs")]
	[InlineData("status extra", "surplus argument")]
	[InlineData("status --schema", "'--schema' needs a value")]
	[InlineData("status --path --connection x", "'--path' needs a value")]
	[InlineData("status --connection a=b --connection a=b", "'--connection' is given more than once")]
	[InlineData("status --path . --path .", "'--path' is given more than once")]
	public async Task BadCommandLine_IsAUsageErrorAsync(string commandLine, string expected)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		ToolRun run = await ToolProcess.RunAsync(UNREACHABLE, commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries));

		AssertUsageError(run, expected);
	}

	// A connection string that the shell or the operator put in the wrong place must not come back in the message.
	[Theory]
	[InlineData("status", "--connection=Password=" + SECRET)]
	[InlineData("status", "Password=" + SECRET)]
	[InlineData("Password=" + SECRET, "status")]
	[InlineData("status --schema", "Password=" + SECRET)]
	public async Task MisplacedSecret_IsNotRepeatedAsync(string commandLine, string argument)
	{
		ArgumentNullException.ThrowIfNull(commandLine);

		ToolRun run = await ToolProcess.RunAsync(UNREACHABLE, [.. commandLine.Split(' '), argument]);

		Assert.Equal(2, run.ExitCode);
		Assert.DoesNotContain(SECRET, run.Output + run.Error, StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	public async Task NoConnectionString_IsAUsageErrorAsync(string? variable)
	{
		ToolRun run = await ToolProcess.RunAsync(variable, "status");

		AssertUsageError(run, ToolProcess.CONNECTION_VARIABLE);
	}

	[Fact]
	public async Task UnknownSchema_IsAUsageErrorThatListsTheSchemasAsync()
	{
		ToolRun run = await ToolProcess.RunAsync(UNREACHABLE, "status", "--schema", "nope");

		AssertUsageError(run, "'nope'");
		Assert.Contains("core, dashboards, logging, nettiller, opsrotaplus, workflow", run.Error, StringComparison.Ordinal);
	}

	[Fact]
	public async Task MissingFolder_IsAUsageErrorAsync()
	{
		ToolRun run = await ToolProcess.RunAsync(UNREACHABLE, "status", "--path", Path.Combine(AppContext.BaseDirectory, "no-such-folder"));

		AssertUsageError(run, "no-such-folder");
	}

	[Fact]
	public async Task FolderWithoutSchemaFile_IsAUsageErrorAsync()
	{
		DirectoryInfo folder = Directory.CreateTempSubdirectory("goldbull-db-tests-");
		try
		{
			ToolRun run = await ToolProcess.RunAsync(UNREACHABLE, "status", "--path", folder.FullName);

			AssertUsageError(run, "schemas.json");
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	[Theory]
	[InlineData("Host=127.0.0.1;Password=first;" + SECRET + "=x")]
	[InlineData("Username=deployer;Password=" + SECRET)]
	[InlineData("Host=127.0.0.1;Port=abc;Password=" + SECRET)]
	public async Task UnusableConnectionString_IsAUsageErrorWithoutItAsync(string connection)
	{
		ToolRun run = await ToolProcess.RunAsync(null, "status", "--connection", connection);

		AssertUsageError(run, "connection string");
		Assert.DoesNotContain(SECRET, run.Error, StringComparison.OrdinalIgnoreCase);
	}

	[Theory]
	[InlineData("status")]
	[InlineData("plan")]
	[InlineData("apply")]
	public async Task UnreachableServer_FailsWithoutTheConnectionStringAsync(string command)
	{
		ToolRun run = await ToolProcess.RunAsync(UNREACHABLE, command);

		Assert.Equal(1, run.ExitCode);
		Assert.Empty(run.Output);
		Assert.StartsWith("error: ", run.Error, StringComparison.Ordinal);
		Assert.Contains("127.0.0.1:1", run.Error, StringComparison.Ordinal);
		Assert.DoesNotContain(SECRET, run.Error, StringComparison.Ordinal);
		Assert.Single(run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
	}

	private static void AssertUsageError(ToolRun run, string expected)
	{
		Assert.Equal(2, run.ExitCode);
		Assert.Empty(run.Output);
		Assert.StartsWith("error: ", run.Error, StringComparison.Ordinal);
		Assert.Contains(expected, run.Error, StringComparison.Ordinal);
		Assert.Single(run.Error.Split('\n', StringSplitOptions.RemoveEmptyEntries));
	}
}
