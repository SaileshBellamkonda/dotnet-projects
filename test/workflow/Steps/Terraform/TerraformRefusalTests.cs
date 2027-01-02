// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Terraform;

/// <summary>Everything that is refused is refused before a process starts: the deny by default rule of the steps.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TerraformRefusalTests
{
	private const string HASH = "0000000000000000000000000000000000000000000000000000000000000000";
	private const string ID = "0123456789abcdef0123456789abcdef";

	private static async Task<string> RefusedAsync(TerraformStepsHost host, Func<Task> run)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(run).ConfigureAwait(true);
		Assert.Empty(host.Started);
		Assert.DoesNotContain(TerraformStepsHost.TOKEN, failure.Message, StringComparison.Ordinal);
		return failure.Message;
	}

	[Theory]
	[InlineData("missing")]
	[InlineData("Network")]
	[InlineData("../outside")]
	[InlineData("")]
	public async Task AWorkspaceThatIsNotConfigured_IsRefusedByEveryStep(string workspace)
	{
		using TerraformStepsHost host = new();
		CancellationToken token = TestContext.Current.CancellationToken;

		_ = await RefusedAsync(host, () => host.Steps.PlanV1Async(new TerraformPlanRequestV1(workspace), context: null, token));
		_ = await RefusedAsync(host, () => host.Steps.ApplyV1Async(new TerraformApplyRequestV1(workspace, ID, HASH), context: null, token));
		_ = await RefusedAsync(host, () => host.Steps.OutputV1Async(new TerraformOutputRequestV1(workspace), token));
	}

	[Theory]
	[InlineData("binary", "BinaryPath")]
	[InlineData("root", "WorkspaceRoot")]
	[InlineData("plans", "PlanDirectory")]
	[InlineData("workspaces", "workspace")]
	public async Task AMissingOption_IsRefused(string option, string expected)
	{
		using TerraformStepsHost host = new((options, _) =>
		{
			switch (option)
			{
				case "binary": options.BinaryPath = string.Empty; break;
				case "root": options.WorkspaceRoot = string.Empty; break;
				case "plans": options.PlanDirectory = string.Empty; break;
				default: options.Workspaces.Clear(); break;
			}
		});

		Assert.Contains(expected, await RefusedAsync(host, () => host.PlanAsync()), StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("../outside")]
	[InlineData("missing")]
	public async Task ADirectoryOutsideTheRootOrNotThere_IsRefused(string directory)
	{
		using TerraformStepsHost host = new((options, _) => options.Workspaces["network"].Directory = directory);

		_ = await RefusedAsync(host, () => host.PlanAsync());
	}

	[Fact]
	public async Task ALinkThatLeavesTheRoot_IsRefused()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "A link needs a privilege on Windows.");
		using TerraformStepsHost host = new((options, self) =>
		{
			_ = Directory.CreateSymbolicLink(Path.Join(self.Root, "linked"), self.Outside);
			options.Workspaces["network"].Directory = "linked";
		});

		_ = await RefusedAsync(host, () => host.PlanAsync());
	}

	[Theory]
	[InlineData("api_token")]
	[InlineData("API_TOKEN")]
	public async Task ASecretVariableOfTheRequest_IsRefused(string name)
	{
		using TerraformStepsHost host = new();

		Assert.Contains(
			"secret",
			await RefusedAsync(host, () => host.PlanAsync(new TerraformPlanRequestV1("network", TerraformStepsHost.Arguments((name, "x"))))),
			StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("a b")]
	[InlineData("-var")]
	[InlineData("")]
	public async Task AVariableNameThatIsNoIdentifier_IsRefused(string name)
	{
		using TerraformStepsHost host = new();

		_ = await RefusedAsync(host, () => host.PlanAsync(new TerraformPlanRequestV1("network", TerraformStepsHost.Arguments((name, "x")))));
	}

	[Fact]
	public async Task ARemovalPlanWhileDestroyIsOff_IsRefused()
	{
		using TerraformStepsHost host = new();

		Assert.Contains("AllowDestroy", await RefusedAsync(host, () => host.PlanAsync(new TerraformPlanRequestV1("network", Destroy: true))), StringComparison.Ordinal);
	}

	[Fact]
	public async Task ApplyWhileApplyIsOff_IsRefused()
	{
		using TerraformStepsHost host = new(static (options, _) => options.AllowApply = false);

		Assert.Contains(
			"AllowApply",
			await RefusedAsync(host, () => host.Steps.ApplyV1Async(new TerraformApplyRequestV1("network", ID, HASH), context: null, TestContext.Current.CancellationToken)),
			StringComparison.Ordinal);
	}

	[Theory]
	[InlineData("../../etc/passwd", HASH)]
	[InlineData("0123456789abcdef0123456789abcde/", HASH)]
	[InlineData("0123456789ABCDEF0123456789ABCDEF", HASH)]
	[InlineData("..", HASH)]
	[InlineData("", HASH)]
	[InlineData(ID, "abc")]
	[InlineData(ID, "")]
	[InlineData(ID, HASH + "0")]
	public async Task APlanIdOrHashOfAnotherForm_IsRefused(string id, string hash)
	{
		using TerraformStepsHost host = new();

		_ = await RefusedAsync(host, () => host.Steps.ApplyV1Async(new TerraformApplyRequestV1("network", id, hash), context: null, TestContext.Current.CancellationToken));
	}

	[Fact]
	public async Task APlanThatIsNotThere_IsRefused()
	{
		using TerraformStepsHost host = new();

		Assert.Contains(
			"no saved plan",
			await RefusedAsync(host, () => host.Steps.ApplyV1Async(new TerraformApplyRequestV1("network", ID, HASH), context: null, TestContext.Current.CancellationToken)),
			StringComparison.Ordinal);
	}

	[Fact]
	public async Task ASecretVariableThatCannotBeRead_IsRefused()
	{
		using TerraformStepsHost host = new(static (options, _) => options.Workspaces["network"].SecretVariables["api_token"] = "secret:config:Tokens:Missing");

		_ = await RefusedAsync(host, () => host.PlanAsync());
	}

	[Fact]
	public async Task APlanDirectoryOfAnotherAccount_IsRefused()
	{
		// The home of root is there on Linux, is closed to others and belongs to another account than a test run
		const string FOREIGN = "/root";
		Assert.SkipWhen(!OperatingSystem.IsLinux() || Environment.IsPrivilegedProcess, "Needs a folder of another account.");
		if (!OperatingSystem.IsLinux())
		{
			return;
		}

		Assert.SkipWhen(!Directory.Exists(FOREIGN) || File.GetUnixFileMode(FOREIGN) != (UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute),
			"The folder of root has another mode here.");
		using TerraformStepsHost host = new(static (options, _) => options.PlanDirectory = FOREIGN);

		Assert.Contains("PlanDirectory", await RefusedAsync(host, () => host.PlanAsync()), StringComparison.Ordinal);
	}

	[Fact]
	public async Task APlanDirectoryThatOthersCanRead_IsRefused()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "The modes are those of Unix.");
		using TerraformStepsHost host = new((unused, self) =>
		{
			_ = Directory.CreateDirectory(self.Plans);
			if (!OperatingSystem.IsWindows())
			{
				File.SetUnixFileMode(self.Plans, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherRead);
			}
		});

		Assert.Contains("PlanDirectory", await RefusedAsync(host, () => host.PlanAsync()), StringComparison.Ordinal);
	}
}
