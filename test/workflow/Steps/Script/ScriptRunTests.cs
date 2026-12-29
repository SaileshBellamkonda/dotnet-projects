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

	public ScriptRunTests() => ScriptStepsHost.SkipOnWindows();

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

		Assert.Equal("first\nsecond\n", result.StandardOutput);
	}

	/// <summary>No shell reads the command line: an argument is data for the program, whatever it holds.</summary>
	[Fact]
	public async Task RunV1Async_ArgumentsWithoutPattern_ArriveUnchanged()
	{
		string[] arguments = ["""printf '%s\n' "$@" """, "sh", "two words", "a;b", "$(echo x)", "*"];

		ScriptRunResultV1 result = await _host.RunAsync("shell", arguments).ConfigureAwait(true);

		Assert.Equal("two words\na;b\n$(echo x)\n*\n", result.StandardOutput);
	}

	[Fact]
	public async Task RunV1Async_StandardInputAndError_AreCarried()
	{
		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("shell", ["cat; echo problem >&2"], StandardInput: "text in"))
			.ConfigureAwait(true);

		Assert.Equal("text in", result.StandardOutput);
		Assert.Equal("problem\n", result.StandardError);
	}

	[Fact]
	public async Task RunV1Async_WorkingFolderBelowARoot_IsUsed()
	{
		string folder = Directory.CreateDirectory(Path.Join(_host.Root, "sub")).FullName;

		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("shell", ["pwd -P"], WorkingDirectory: folder))
			.ConfigureAwait(true);

		Assert.EndsWith("/work/sub\n", result.StandardOutput, StringComparison.Ordinal);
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
			result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal));
	}

	[Fact]
	public async Task RunV1Async_IdempotencyKey_IsPassedAsAVariable()
	{
		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("environment") { IdempotencyKey = "order-17" })
			.ConfigureAwait(true);

		Assert.Equal("GB_IDEMPOTENCY_KEY=order-17\n", result.StandardOutput);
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
		ScriptRunRequestV1 request = new("shell", ["sleep 60"], Timeout: TimeSpan.FromMilliseconds(500))
		{
			FailOnExitCode = failOnExitCode,
		};

		await Assert.ThrowsAsync<StepFailureException>(() => _host.RunAsync(request)).ConfigureAwait(true);
	}

	[Fact]
	public async Task RunV1Async_DefaultTimeout_AppliesWithoutOneInTheRequest()
	{
		using ScriptStepsHost host = new(static options => options.DefaultTimeout = TimeSpan.FromMilliseconds(500));

		await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync("shell", "sleep 60")).ConfigureAwait(true);
	}

	[Fact]
	public async Task RunV1Async_OutputPastTheLimit_IsCut()
	{
		using ScriptStepsHost host = new(static options => options.MaxOutputLength = 16);

		ScriptRunResultV1 result = await host.RunAsync("shell", "printf '%0100d' 0").ConfigureAwait(true);

		Assert.True(result.Truncated);
		Assert.True(result.StandardOutput.Length <= 16);
	}

	[Fact]
	public async Task RunV1Async_Cancellation_EndsTheStep()
	{
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
		cancel.CancelAfter(TimeSpan.FromMilliseconds(500));

		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _host.Steps.RunV1Async(new ScriptRunRequestV1("shell", ["sleep 60"]), cancel.Token))
			.ConfigureAwait(true);
	}

	public void Dispose() => _host.Dispose();
}
