// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

using GoldBull.Web.WorkflowDemo.Platform;
using GoldBull.Workflow.Steps.Terraform;

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The plan, approve and apply sample: off without a program, and run here on the in-memory store with a shell script as the program.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DemoTerraformTests
{
	// Answers as the documented commands do
	private const string PROGRAM = """
		#!/bin/sh
		case "$1" in
			plan) for a in "$@"; do case "$a" in -out=*) echo plan > "${a#-out=}";; esac; done; exit 2;;
			show) echo '{"format_version":"1.2","resource_changes":[{"address":"terraform_data.release","change":{"actions":["create"]}}]}';;
		esac

		""";

	private static DemoDatabaseSeams Seams => new(
		static _ => throw new InvalidOperationException("No container may be started."),
		static (_, _) => throw new InvalidOperationException("No database may be asked."));

	[Fact]
	public async Task WithoutAProgram_NothingOfTheSampleIsRegistered()
	{
		RunningDemo demo = await Program.StartAsync(
			DemoFixture.Arguments($"--{DemoOptions.STORE_KEY}=InMemory"), Seams, TestContext.Current.CancellationToken);
		await using (demo.ConfigureAwait(true))
		{
			Assert.Null(demo.Api.Services.GetService<ITerraformSteps>());
		}
	}

	[Theory]
	[InlineData("tofu", null)]
	[InlineData("/opt/tofu", "plans")]
	public void APathThatIsNotAbsolute_IsRefused(string binary, string? plans)
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The paths are those of Unix.");
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { [DemoTerraform.BINARY_PATH_KEY] = binary, [DemoTerraform.PLAN_DIRECTORY_KEY] = plans })
			.Build();

		_ = Assert.Throws<DemoStartupException>(() => DemoTerraform.Read(configuration));
	}

	[Fact]
	public async Task AnInfrastructureChange_IsPlannedApprovedAndApplied()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in for the program is a shell script.");
		DirectoryInfo folder = Directory.CreateTempSubdirectory("demo-terraform-");
		try
		{
			string program = Path.Join(folder.FullName, "tofu");
			await File.WriteAllTextAsync(program, PROGRAM.ReplaceLineEndings("\n"), TestContext.Current.CancellationToken);
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(program, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
			}

			RunningDemo demo = await Program.StartAsync(
				DemoFixture.Arguments(
					$"--{DemoOptions.STORE_KEY}=InMemory",
					$"--{DemoTerraform.BINARY_PATH_KEY}={program}",
					$"--{DemoTerraform.PLAN_DIRECTORY_KEY}={Path.Join(folder.FullName, "plans")}"),
				Seams,
				TestContext.Current.CancellationToken);
			await using (demo.ConfigureAwait(true))
			{
				using DemoHubDriver platform = new(demo, DemoHubs.PLATFORM);
				string id = DemoHubDriver.NewId();
				await platform.StartAsync(InfrastructureChangeWorkflow.NAME, id, new InfrastructureChangeInput());

				WorkflowApprovalResponse approval = await PendingAsync(platform, id);
				Assert.Contains("SHA-256", approval.Description, StringComparison.Ordinal);
				using ApiResponse<string> decided = await platform.Approvals.DecideApprovalAsync(
					DemoHubs.PLATFORM, approval.ApprovalId, new DecideApprovalRequest { Decision = "Approve" }, TestContext.Current.CancellationToken);
				Assert.True(decided.IsSuccessStatusCode, decided.Error?.Message);

				InfrastructureChangeDecision result = await platform.ResultAsync<InfrastructureChangeDecision>(id);
				Assert.Equal(InfrastructureChangeOutcome.Applied, result.Outcome);
				Assert.Contains(result.PlanSha256, approval.Description, StringComparison.Ordinal);
			}
		}
		finally
		{
			folder.Delete(recursive: true);
		}
	}

	private static async Task<WorkflowApprovalResponse> PendingAsync(DemoHubDriver platform, string instanceId)
	{
		Stopwatch waited = Stopwatch.StartNew();
		string last = "no answer";
		while (waited.Elapsed < TimeSpan.FromSeconds(90))
		{
			using ApiResponse<WorkflowApprovalPageResponse> page = await platform.Approvals
				.ListApprovalsAsync(DemoHubs.PLATFORM, instanceId: instanceId, cancellationToken: TestContext.Current.CancellationToken)
				.ConfigureAwait(false);
			if (page.Content?.Approvals is [WorkflowApprovalResponse approval, ..])
			{
				return approval;
			}

			last = $"status {page.StatusCode}, {page.Content?.Approvals.Count ?? 0} approvals, {page.Error?.Message}";
			await Task.Delay(100, TestContext.Current.CancellationToken).ConfigureAwait(false);
		}

		throw new TimeoutException($"No approval was opened. The last answer: {last}");
	}
}
