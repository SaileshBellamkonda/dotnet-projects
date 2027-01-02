// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json;

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>Plan, with the JSON form of a plan as the documentation of the tool shows it.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformPlanTests
{
	private const string CHANGES = """
		{"format_version":"1.2","resource_changes":[
			{"address":"null_resource.new","change":{"actions":["create"],"after":{"secret":"value-of-state"}}},
			{"address":"null_resource.edit","change":{"actions":["update"]}},
			{"address":"null_resource.swap","change":{"actions":["delete","create"]}},
			{"address":"null_resource.swap2","change":{"actions":["create","delete"]}},
			{"address":"null_resource.gone","change":{"actions":["delete"]}},
			{"address":"null_resource.same","change":{"actions":["no-op"]}},
			{"address":"data.null_data_source.read","change":{"actions":["read"]}}]}
		""";

	[Fact]
	public async Task Plan_CountsAndNamesWhatChanges_WithoutAnyValue()
	{
		using TerraformStepsHost host = new() { PlanJson = CHANGES };

		TerraformPlanResultV1 plan = await host.PlanAsync();

		Assert.True(plan.HasChanges);
		Assert.Equal((3, 1, 3), (plan.Add, plan.Change, plan.Destroy));
		Assert.Equal(
			["null_resource.new create", "null_resource.edit update", "null_resource.swap delete,create", "null_resource.swap2 create,delete", "null_resource.gone delete"],
			plan.Resources.Select(static resource => $"{resource.Address} {resource.Action}"));
		Assert.DoesNotContain("value-of-state", JsonSerializer.Serialize(plan), StringComparison.Ordinal);
		Assert.Equal(["init", "plan", "show"], host.Commands);
		string file = Assert.Single(host.PlanFiles());
		Assert.Contains(plan.PlanId, file, StringComparison.Ordinal);
		Assert.Equal(Convert.ToHexString(SHA256.HashData(await File.ReadAllBytesAsync(file, TestContext.Current.CancellationToken))), plan.PlanSha256, ignoreCase: true);
	}

	[Fact]
	public async Task Plan_WithoutChanges_SaysSo()
	{
		using TerraformStepsHost host = new() { PlanExitCode = 0, PlanJson = """{"format_version":"1.2"}""" };

		TerraformPlanResultV1 plan = await host.PlanAsync();

		Assert.False(plan.HasChanges);
		Assert.Empty(plan.Resources);
	}

	[Theory]
	[InlineData("init")]
	[InlineData("plan")]
	public async Task Plan_ThatFails_NamesTheCommandAndTheExitCode_AndNoText(string command)
	{
		using TerraformStepsHost host = new() { ErrorText = "bad " + TerraformStepsHost.TOKEN };
		if (command == "init")
		{
			host.InitExitCode = 1;
		}
		else
		{
			host.PlanExitCode = 1;
		}

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PlanAsync());

		Assert.Contains($"{command} ended with exit code 1", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(TerraformStepsHost.TOKEN, failure.ToString(), StringComparison.Ordinal);
		Assert.NotEmpty(host.Log.Entries);
		Assert.DoesNotContain(TerraformStepsHost.TOKEN, string.Join('\n', host.Log.Entries), StringComparison.Ordinal);
		Assert.Empty(host.PlanFiles());
	}

	[Theory]
	[InlineData("not json")]
	[InlineData("[]")]
	[InlineData("""{"resource_changes":[]}""")]
	[InlineData("""{"format_version":"2.0"}""")]
	[InlineData("""{"format_version":"1.2","resource_changes":[{"address":"a"}]}""")]
	public async Task Plan_ThatCannotBeRead_IsRefused_AndLeavesNoFile(string json)
	{
		using TerraformStepsHost host = new() { PlanJson = json };

		_ = await Assert.ThrowsAsync<StepFailureException>(() => host.PlanAsync());

		Assert.Empty(host.PlanFiles());
	}

	[Fact]
	public async Task Plan_WhoseJsonPassesTheCap_IsRefused()
	{
		using TerraformStepsHost host = new(static (options, _) => options.MaxPlanJsonBytes = 64) { PlanJson = CHANGES };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.PlanAsync());

		Assert.Contains("MaxPlanJsonBytes", failure.Message, StringComparison.Ordinal);
		Assert.Empty(host.PlanFiles());
	}

	[Fact]
	public async Task Plan_CutsTheResourceList_ButNotTheCounts()
	{
		using TerraformStepsHost host = new(static (options, _) => options.MaxOutputLength = 40) { PlanJson = CHANGES };

		TerraformPlanResultV1 plan = await host.PlanAsync();

		Assert.True(plan.Truncated);
		Assert.True(plan.Resources.Count < 5);
		Assert.Equal(3, plan.Add);
	}

	[Fact]
	public async Task Plan_GivesVariablesInAPrivateFile_ThatIsDeleted()
	{
		string? content = null;
		string? file = null;
		UnixFileMode mode = default;
		using TerraformStepsHost host = new();
		host.Running = async (request, cancellationToken) =>
		{
			if (request.Arguments[0] == "plan")
			{
				file = request.Arguments.Single(static argument => argument.StartsWith("-var-file=", StringComparison.Ordinal))[10..];
				content = await File.ReadAllTextAsync(file, cancellationToken).ConfigureAwait(false);
				if (!OperatingSystem.IsWindows())
				{
					mode = File.GetUnixFileMode(file);
				}
			}
		};

		_ = await host.PlanAsync(new TerraformPlanRequestV1("network", TerraformStepsHost.Arguments(("region", "${file(\"/x\")}"), ("count", 3))));

		using JsonDocument variables = JsonDocument.Parse(content!);
		Assert.Equal("${file(\"/x\")}", variables.RootElement.GetProperty("region").GetString());
		Assert.Equal(3, variables.RootElement.GetProperty("count").GetInt32());
		Assert.Equal(TerraformStepsHost.TOKEN, variables.RootElement.GetProperty("api_token").GetString());
		Assert.EndsWith(".tfvars.json", file, StringComparison.Ordinal);
		Assert.False(File.Exists(file));
		if (!OperatingSystem.IsWindows())
		{
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, mode);
			Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(host.Plans));
		}

		foreach (ProcessRunRequest request in host.Started)
		{
			Assert.DoesNotContain(TerraformStepsHost.TOKEN, string.Join(' ', [.. request.Arguments, .. request.Environment.Values]), StringComparison.Ordinal);
			Assert.DoesNotContain("${file", string.Join(' ', request.Arguments), StringComparison.Ordinal);
			Assert.Equal(host.Workspace, request.WorkingDirectory);
		}
	}

	[Fact]
	public async Task Plan_PassesTheDocumentedFlags()
	{
		using TerraformStepsHost host = new(static (options, _) => options.AllowDestroy = true);

		_ = await host.PlanAsync(new TerraformPlanRequestV1("network", Destroy: true));

		ProcessRunRequest plan = host.Started.Single(static request => request.Arguments[0] == "plan");
		Assert.Superset(new HashSet<string> { "-input=false", "-no-color", "-detailed-exitcode", "-destroy" }, plan.Arguments.ToHashSet());
		Assert.Equal(["init", "-input=false", "-no-color"], host.Started.First().Arguments);
	}

	[Fact]
	public async Task Plan_GivesTheProgramOnlyWhatIsInherited()
	{
		// Names of this run only: the variables are those of the whole test process
		string inherited = "GB_TEST_TF_INHERITED_" + Guid.NewGuid().ToString("N");
		string other = "GB_TEST_TF_OTHER_" + Guid.NewGuid().ToString("N");
		Environment.SetEnvironmentVariable(inherited, "yes");
		Environment.SetEnvironmentVariable(other, "no");
		try
		{
			using TerraformStepsHost host = new((options, _) => options.InheritedEnvironment.Add(inherited));

			_ = await host.PlanAsync();

			IReadOnlyDictionary<string, string> environment = host.Started.First().Environment;
			Assert.Equal([inherited, "TF_INPUT", "TF_IN_AUTOMATION"], environment.Keys.Order(StringComparer.Ordinal));
		}
		finally
		{
			Environment.SetEnvironmentVariable(inherited, null);
			Environment.SetEnvironmentVariable(other, null);
		}
	}

	[Fact]
	public async Task Plan_ReplacesASecretInAnAddress()
	{
		using TerraformStepsHost host = new()
		{
			PlanJson = $$$"""{"format_version":"1.2","resource_changes":[{"address":"a.b[\"{{{TerraformStepsHost.TOKEN}}}\"]","change":{"actions":["create"]}}]}""",
		};

		TerraformPlanResultV1 plan = await host.PlanAsync();

		Assert.Equal("a.b[\"[redacted]\"]", Assert.Single(plan.Resources).Address);
	}

	[Fact]
	public async Task Plan_RemovesExpiredPlanFiles_AndKeepsOtherFiles()
	{
		MovedClock clock = new();
		using TerraformStepsHost host = new(clock: clock);
		_ = await host.PlanAsync();
		string old = Assert.Single(host.PlanFiles());
		string other = Path.Join(host.Plans, "notes.txt");
		await File.WriteAllTextAsync(other, "kept", TestContext.Current.CancellationToken);
		clock.Offset = TimeSpan.FromHours(25);

		_ = await host.PlanAsync();

		Assert.False(File.Exists(old));
		Assert.True(File.Exists(other));
	}

	[Fact]
	public void TheHostStart_RemovesExpiredPlanFiles()
	{
		MovedClock clock = new() { Offset = TimeSpan.FromHours(25) };
		string? old = null;
		using TerraformStepsHost host = new(
			(unused, self) =>
			{
				_ = Directory.CreateDirectory(self.Plans);
				old = Path.Join(self.Plans, new string('a', 64) + ".0123456789abcdef0123456789abcdef.tfplan");
				File.WriteAllText(old, "plan");
			},
			clock);

		host.Services.GetRequiredService<IStartupValidator>().Validate();

		Assert.False(File.Exists(old));
	}
}
