// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Apps.Cli.Database;

/// <summary>
/// Smoke test of the entry point of the tool, run as a process.
/// </summary>
public sealed class ProgramTests
{
	private const string PROGRAM_ASSEMBLY_FILE = "GoldBull.Apps.Cli.Database.dll";

	/// <summary>
	/// Verifies that the program starts and ends with exit code 0.
	/// </summary>
	/// <returns>A <see cref="Task"/> that represents the asynchronous test.</returns>
	[Fact]
	[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
	public async Task Main_NoArguments_ExitsWithZeroAsync()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;
		ProcessStartInfo startInfo = new(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
		{
			ArgumentList = { Path.Combine(AppContext.BaseDirectory, PROGRAM_ASSEMBLY_FILE) },
		};

		using Process? process = Process.Start(startInfo);
		Assert.NotNull(process);
		await process.WaitForExitAsync(cancellationToken);

		Assert.Equal(0, process.ExitCode);
	}
}
