// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

namespace GoldBull.Workflow.Steps.Script;

/// <summary>What a program that <c>Script/Run</c> starts receives, and how its end is judged.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptRunTests : IDisposable
{
	private readonly ScriptStepsHost _host = new();

	// On Windows a loop of cmd.exe itself, which needs no other program and leaves no child behind
	private static string Sleep => ScriptStepsHost.Script("sleep 60", "for /l %i in (1,0,1) do @rem");

	[Fact]
	public async Task RunV1Async_CommandWithoutArguments_Runs()
	{
		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("fixed")).ConfigureAwait(true);

		Assert.Equal(0, result.ExitCode);
		Assert.False(result.Truncated);
		Assert.True(result.Duration > TimeSpan.Zero);
		Assert.True(File.Exists(_host.Marker));
	}

	[Fact]
	public async Task RunV1Async_ArgumentsThatMatch_ArriveInOrder()
	{
		ScriptRunResultV1 result = await _host.RunAsync("words", "first", "second").ConfigureAwait(true);

		Assert.Equal("first\nsecond\n", ScriptStepsHost.Lines(result.StandardOutput));
	}

	/// <summary>No shell reads the command line: an argument is data for the program, whatever it holds.</summary>
	[Fact]
	public async Task RunV1Async_ArgumentsWithoutPattern_ArriveUnchanged()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "cmd.exe reads its own command line; the Windows test uses a program that does not.");
		string[] arguments = ["""printf '%s\n' "$@" """, "sh", "two words", "a;b", "$(echo x)", "*"];

		ScriptRunResultV1 result = await _host.RunAsync("shell", arguments).ConfigureAwait(true);

		Assert.Equal("two words\na;b\n$(echo x)\n*\n", result.StandardOutput);
	}

	/// <summary>The same on Windows, with a PowerShell script file, which gets its arguments as they are.</summary>
	[Fact]
	public async Task RunV1Async_ArgumentsWithoutPattern_ArriveUnchangedOnWindows()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows PowerShell is a Windows program.");
		string script = Path.Join(_host.Outside, "print.ps1");
		await File.WriteAllTextAsync(script, "foreach ($value in $args) { [Console]::Out.Write($value + \"`n\") }", TestContext.Current.CancellationToken)
			.ConfigureAwait(true);
		using ScriptStepsHost host = new(options =>
		{
			ScriptCommandOptions printer = ScriptStepsHost.Command(
				Path.Join(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe"),
				"-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script);
			printer.AllowArguments = true;
			options.Commands["printer"] = printer;
			options.InheritedEnvironment.Add("SystemRoot");
		});

		ScriptRunResultV1 result = await host.RunAsync("printer", "two words", "a;b", "$(echo x)", "*", "a&b", "%OS%").ConfigureAwait(true);

		Assert.Equal("two words\na;b\n$(echo x)\n*\na&b\n%OS%\n", result.StandardOutput);
	}

	[Fact]
	public async Task RunV1Async_StandardInputAndError_AreCarried()
	{
		string script = ScriptStepsHost.Script(
			"cat; echo problem >&2", $"{Path.Join(Environment.SystemDirectory, "findstr.exe")} .* & echo problem>&2");

		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("shell", [script], StandardInput: "text in"))
			.ConfigureAwait(true);

		// findstr may end the last line that it passes on
		Assert.Equal("text in", OperatingSystem.IsWindows() ? result.StandardOutput.TrimEnd() : result.StandardOutput);
		Assert.Equal("problem\n", ScriptStepsHost.Lines(result.StandardError));
	}

	[Fact]
	public async Task RunV1Async_WorkingFolderBelowARoot_IsUsed()
	{
		string folder = Directory.CreateDirectory(Path.Join(_host.Root, "sub")).FullName;

		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("shell", [ScriptStepsHost.Script("pwd -P", "cd")], WorkingDirectory: folder))
			.ConfigureAwait(true);

		Assert.EndsWith(ScriptStepsHost.Script("/work/sub\n", "\\work\\sub\n"), ScriptStepsHost.Lines(result.StandardOutput), StringComparison.Ordinal);
	}

	/// <summary>The program gets the variables the host lets it inherit and those the request may set, and no other.</summary>
	[Fact]
	public async Task RunV1Async_Environment_IsBuiltFromTheAllowedNames()
	{
		string inherited = $"GB_TEST_INHERITED_{Guid.NewGuid():N}";
		string private_ = $"GB_TEST_PRIVATE_{Guid.NewGuid():N}";
		Environment.SetEnvironmentVariable(inherited, "from the worker");
		Environment.SetEnvironmentVariable(private_, "not to be seen");
		using ScriptStepsHost host = new(options => options.InheritedEnvironment.Add(inherited));

		ScriptRunResultV1 result = await host.RunAsync(new ScriptRunRequestV1(
			"environment", Environment: new Dictionary<string, string> { ["GB_TEST_ALLOWED"] = "from the request" })).ConfigureAwait(true);

		Assert.Equal(
			["GB_TEST_ALLOWED=from the request", $"{inherited}=from the worker"],
			ScriptStepsHost.Lines(result.StandardOutput).Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
	}

	/// <summary>Windows takes names that differ in case for one variable, so the variable of the request replaces the inherited one.</summary>
	[Fact]
	public async Task RunV1Async_VariableInAnotherCase_ReplacesTheInheritedOne()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere names that differ in case are two variables.");
		string requested = $"gb_test_case_{Guid.NewGuid():N}";
		string name = requested.ToUpperInvariant();
		Environment.SetEnvironmentVariable(name, "of the worker");
		using ScriptStepsHost host = new(options =>
		{
			options.InheritedEnvironment.Add(name);
			options.Commands["environment"].AllowedEnvironment.Add(requested);
		});

		ScriptRunResultV1 result = await host.RunAsync(
			new ScriptRunRequestV1("environment", Environment: new Dictionary<string, string> { [requested] = "of the request" })).ConfigureAwait(true);

		Assert.Equal($"{name}=of the request\n", ScriptStepsHost.Lines(result.StandardOutput));
	}

	[Fact]
	public async Task RunV1Async_IdempotencyKey_IsPassedAsAVariable()
	{
		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("environment") { IdempotencyKey = "order-17" })
			.ConfigureAwait(true);

		Assert.Equal("GB_IDEMPOTENCY_KEY=order-17\n", ScriptStepsHost.Lines(result.StandardOutput));
	}

	[Fact]
	public async Task RunV1Async_OtherExitCode_Fails()
		=> await Assert.ThrowsAsync<StepFailureException>(() => _host.RunAsync("shell", "exit 3")).ConfigureAwait(true);

	/// <summary>A listed code is a success, and with <c>FailOnExitCode</c> off every code is returned.</summary>
	[Theory]
	[InlineData(true, true)]
	[InlineData(false, false)]
	public async Task RunV1Async_AcceptedExitCode_IsReturned(bool listed, bool failOnExitCode)
	{
		ScriptRunRequestV1 request = new("shell", ["exit 3"])
		{
			SuccessExitCodes = listed ? [0, 3] : [0],
			FailOnExitCode = failOnExitCode,
		};

		ScriptRunResultV1 result = await _host.RunAsync(request).ConfigureAwait(true);

		Assert.Equal(3, result.ExitCode);
	}

	/// <summary>A program that runs too long fails the step, also when exit codes are not judged.</summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunV1Async_ProgramPastItsTimeout_Fails(bool failOnExitCode)
	{
		ScriptRunRequestV1 request = new("shell", [Sleep], Timeout: TimeSpan.FromMilliseconds(500))
		{
			FailOnExitCode = failOnExitCode,
		};

		await Assert.ThrowsAsync<StepFailureException>(() => _host.RunAsync(request)).ConfigureAwait(true);
	}

	[Fact]
	public async Task RunV1Async_DefaultTimeout_AppliesWithoutOneInTheRequest()
	{
		using ScriptStepsHost host = new(static options => options.DefaultTimeout = TimeSpan.FromMilliseconds(500));

		await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync("shell", Sleep)).ConfigureAwait(true);
	}

	[Fact]
	public async Task RunV1Async_OutputPastTheLimit_IsCut()
	{
		using ScriptStepsHost host = new(static options => options.MaxOutputLength = 16);

		ScriptRunResultV1 result = await host.RunAsync("shell", ScriptStepsHost.Script("printf '%0100d' 0", "echo " + new string('0', 100))).ConfigureAwait(true);

		Assert.True(result.Truncated);
		Assert.True(result.StandardOutput.Length <= 16);
	}

	[Fact]
	public async Task RunV1Async_Cancellation_EndsTheStep()
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancel.CancelAfter(TimeSpan.FromMilliseconds(500));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _host.Steps.RunV1Async(new ScriptRunRequestV1("shell", [Sleep]), cancel.Token))
			.ConfigureAwait(true);
	}

	public void Dispose() => _host.Dispose();
}
