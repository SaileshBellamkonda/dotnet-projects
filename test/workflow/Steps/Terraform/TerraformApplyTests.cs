// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>Apply runs the approved plan file and nothing else.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformApplyTests
{
	private static async Task<string> RefusedApplyAsync(TerraformStepsHost host, TerraformPlanResultV1 plan, string workspace = "network")
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.ApplyAsync(plan, workspace)).ConfigureAwait(true);
		Assert.DoesNotContain("apply", host.Commands);
		return failure.Message;
	}

	private static string Changing(params string[] actions)
		=> $$$"""{"format_version":"1.2","resource_changes":[{"address":"a.b","change":{"actions":[{{{string.Join(',', actions.Select(static action => $"\"{action}\""))}}}]}}]}""";

	[Fact]
	public async Task Apply_RunsTheSavedFile_AndRemovesIt()
	{
		using TerraformStepsHost host = new();
		TerraformPlanResultV1 plan = await host.PlanAsync();

		TerraformApplyResultV1 result = await host.ApplyAsync(plan with { PlanSha256 = plan.PlanSha256.ToUpperInvariant() });

		Assert.Equal("Apply complete!", result.Output);
		ProcessRunRequest apply = host.Started.Single(static request => request.Arguments[0] == "apply");
		Assert.Contains(plan.PlanId, apply.Arguments[^1], StringComparison.Ordinal);
		Assert.StartsWith(host.Plans, apply.Arguments[^1], StringComparison.Ordinal);
		Assert.Equal(["apply", "-input=false", "-no-color"], apply.Arguments.Take(3));
		Assert.Equal(TimeSpan.FromMinutes(5), apply.StopGracePeriod);
		Assert.Empty(host.PlanFiles());
		Assert.Contains("no saved plan", (await Assert.ThrowsAsync<StepFailureException>(() => host.ApplyAsync(plan))).Message, StringComparison.Ordinal);
	}

	[Fact]
	public async Task Apply_OfAChangedFile_IsRefused_AndTheFileStays()
	{
		using TerraformStepsHost host = new();
		TerraformPlanResultV1 plan = await host.PlanAsync();
		await File.AppendAllTextAsync(Assert.Single(host.PlanFiles()), "x", TestContext.Current.CancellationToken);

		Assert.Contains("hash", await RefusedApplyAsync(host, plan), StringComparison.Ordinal);
		Assert.Single(host.PlanFiles());
	}

	[Fact]
	public async Task Apply_OfAPlanOfAnotherWorkspace_IsRefused()
	{
		using TerraformStepsHost host = new();
		TerraformPlanResultV1 plan = await host.PlanAsync();

		Assert.Contains("no saved plan", await RefusedApplyAsync(host, plan, "other"), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Apply_OfAnExpiredPlan_IsRefused_AndRemovesIt()
	{
		MovedClock clock = new();
		using TerraformStepsHost host = new(clock: clock);
		TerraformPlanResultV1 plan = await host.PlanAsync();
		clock.Offset = TimeSpan.FromHours(25);

		Assert.Contains("PlanRetention", await RefusedApplyAsync(host, plan), StringComparison.Ordinal);
		Assert.Empty(host.PlanFiles());
	}

	[Theory]
	[InlineData("delete")]
	[InlineData("delete", "create")]
	[InlineData("create", "delete")]
	[InlineData("something-new")]
	public async Task Apply_ThatRemovesWhileDestroyIsOff_IsRefused_JudgedFromTheFile(params string[] actions)
	{
		using TerraformStepsHost host = new();
		host.PlanJson = Changing(actions);
		TerraformPlanResultV1 plan = await host.PlanAsync();

		Assert.Contains("AllowDestroy", await RefusedApplyAsync(host, plan), StringComparison.Ordinal);
		ProcessRunRequest shown = host.Started.Last(static request => request.Arguments[0] == "show");
		Assert.Contains(plan.PlanId, shown.Arguments[^1], StringComparison.Ordinal);
		Assert.Single(host.PlanFiles());
	}

	[Theory]
	[InlineData("not json")]
	[InlineData("{}")]
	public async Task Apply_OfAPlanThatCannotBeRead_IsRefused(string json)
	{
		using TerraformStepsHost host = new();
		TerraformPlanResultV1 plan = await host.PlanAsync();
		host.PlanJson = json;

		_ = await RefusedApplyAsync(host, plan);
	}

	[Fact]
	public async Task Apply_ThatRemovesWhileDestroyIsOn_Runs()
	{
		using TerraformStepsHost host = new(static (options, _) => options.AllowDestroy = true);
		host.PlanJson = Changing("delete");
		TerraformPlanResultV1 plan = await host.PlanAsync();

		_ = await host.ApplyAsync(plan);

		Assert.Contains("apply", host.Commands);
	}

	[Theory]
	[InlineData(1, false, ProcessStop.None, "exit code 1")]
	[InlineData(1, true, ProcessStop.Graceful, "was stopped")]
	[InlineData(137, true, ProcessStop.Killed, "state may be locked")]
	public async Task Apply_ThatFails_RemovesThePlan_AndSaysWhy(int exitCode, bool timedOut, ProcessStop stop, string expected)
	{
		using TerraformStepsHost host = new() { ErrorText = TerraformStepsHost.TOKEN, ApplyOutput = TerraformStepsHost.TOKEN };
		TerraformPlanResultV1 plan = await host.PlanAsync();
		host.ApplyResult = new ProcessRunResult(exitCode, string.Empty, TerraformStepsHost.TOKEN, false, timedOut, stop, TimeSpan.Zero);

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.ApplyAsync(plan));

		Assert.Contains(expected, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TerraformStepsHost.TOKEN, failure + string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
		Assert.Empty(host.PlanFiles());
	}

	[Fact]
	public async Task Apply_ThatIsCancelled_RemovesThePlan()
	{
		using TerraformStepsHost host = new();
		TerraformPlanResultV1 plan = await host.PlanAsync();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		host.Running = async (request, cancellationToken) =>
		{
			if (request.Arguments[0] == "apply")
			{
				await cancel.CancelAsync().ConfigureAwait(false);
				cancellationToken.ThrowIfCancellationRequested();
			}
		};

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			() => host.Steps.ApplyV1Async(new TerraformApplyRequestV1("network", plan.PlanId, plan.PlanSha256), context: null, cancel.Token));

		Assert.Empty(host.PlanFiles());
		// The program may have been killed, and the cancellation alone does not say so
		Assert.Contains("state may be locked", string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(true, null)]
	[InlineData(false, "prod")]
	public async Task Apply_OfAPlanOfAnotherRegistrationThatSharesThePlanDirectory_IsRefused(bool otherDirectory, string? key)
	{
		using TerraformStepsHost dev = new(static (options, _) => options.AllowApply = false);
		using TerraformStepsHost prod = new(
			(options, _) =>
			{
				options.PlanDirectory = dev.Plans;
				if (!otherDirectory)
				{
					options.WorkspaceRoot = dev.Root;
				}
			},
			serviceKey: key);
		TerraformPlanResultV1 plan = await dev.PlanAsync();

		Assert.Contains("no saved plan", await RefusedApplyAsync(prod, plan), StringComparison.Ordinal);
		Assert.Single(dev.PlanFiles());
	}

	[Fact]
	public async Task Apply_OfAPlanOfAnotherWorkflowInstance_IsRefused()
	{
		using TerraformStepsHost host = new();
		TerraformPlanResultV1 plan = await host.PlanAsync(context: TerraformStepsHost.Instance("order-1"));

		foreach (StepRunContext? other in (StepRunContext?[])[TerraformStepsHost.Instance("order-2"), null])
		{
			StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.ApplyAsync(plan, context: other));
			Assert.Contains("no saved plan", failure.Message, StringComparison.Ordinal);
		}

		// The execution can be another one, as after the workflow continued as new
		_ = await host.ApplyAsync(plan, context: TerraformStepsHost.Instance("order-1"));
	}

	[Fact]
	public async Task Apply_KeepsItsPlanFileWhileItRuns_HoweverOldThePlanIs()
	{
		MovedClock clock = new();
		using TerraformStepsHost host = new(clock: clock);
		TerraformPlanResultV1 plan = await host.PlanAsync();
		TerraformStepOptions options = host.Services.GetRequiredService<IOptionsMonitor<TerraformStepOptions>>().CurrentValue;
		string[] during = [];
		host.Running = (request, _) =>
		{
			if (request.Arguments[0] == "apply")
			{
				clock.Offset = TimeSpan.FromHours(25);
				TerraformPlanStore.RemoveExpired(options, clock);
				during = host.PlanFiles();
			}

			return Task.CompletedTask;
		};
		clock.Offset = TimeSpan.FromHours(23);

		_ = await host.ApplyAsync(plan);

		Assert.Single(during);
	}

	[Fact]
	public async Task Apply_ThatIsRefused_DoesNotRenewTheRetention()
	{
		MovedClock clock = new();
		using TerraformStepsHost host = new(clock: clock);
		TerraformPlanResultV1 plan = await host.PlanAsync();
		clock.Offset = TimeSpan.FromHours(23);
		_ = await RefusedApplyAsync(host, plan with { PlanSha256 = new string('0', 64) });
		clock.Offset = TimeSpan.FromHours(25);

		Assert.Contains("PlanRetention", await RefusedApplyAsync(host, plan), StringComparison.Ordinal);
	}

	[Fact]
	public async Task Apply_ReplacesSecretsBeforeItCutsTheOutput_AndKeepsTheEnd()
	{
		// Cutting first would split the secret and leave its end in the text
		using TerraformStepsHost host = new(static (options, _) => options.MaxOutputLength = 20)
		{
			ApplyOutput = new string('a', 30) + TerraformStepsHost.TOKEN + " done",
		};
		TerraformPlanResultV1 plan = await host.PlanAsync();

		TerraformApplyResultV1 result = await host.ApplyAsync(plan);

		Assert.True(result.Truncated);
		Assert.Equal("aaaaa[redacted] done", result.Output);
	}

	[Fact]
	public async Task Apply_WithARealProgram_IsAskedToStopBeforeItIsKilled()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The stand-in for the program is a shell script.");
		string? marker = null;
		using TerraformStepsHost host = new(
			(options, self) =>
			{
				marker = Path.Join(self.Outside, "asked");
				string binary = Path.Join(self.Outside, "tofu");
				File.WriteAllText(binary, $$"""
					#!/bin/sh
					case "$1" in
						plan) for a in "$@"; do case "$a" in -out=*) echo plan > "${a#-out=}";; esac; done; exit 2;;
						show) echo '{"format_version":"1.2"}';;
						apply) trap 'echo asked > "{{marker}}"; exit 1' INT; sleep 60 & wait;;
					esac

					""".ReplaceLineEndings("\n"));
				if (!OperatingSystem.IsWindows())
				{
					File.SetUnixFileMode(binary, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
				}

				options.BinaryPath = binary;
				// Also bounds init, plan and show of the stand-in, so it leaves a loaded machine room to reach apply
				options.Timeout = TimeSpan.FromSeconds(20);
				options.ApplyStopGracePeriod = TimeSpan.FromSeconds(10);
				options.InheritedEnvironment.Add("PATH");
			},
			realProcess: true);
		TerraformPlanResultV1 plan = await host.PlanAsync();

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.ApplyAsync(plan));

		Assert.True(File.Exists(marker));
		Assert.Contains("was stopped", failure.Message, StringComparison.Ordinal);
	}
}
