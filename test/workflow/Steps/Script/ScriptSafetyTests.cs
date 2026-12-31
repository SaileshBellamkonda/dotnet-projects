// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;

using GoldBull.Workflow.Steps.Script.Internal;

namespace GoldBull.Workflow.Steps.Script;

/// <summary>Limits of a request, the places a program may be and run in, and what a failure and a log entry must not repeat.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ScriptSafetyTests : IDisposable
{
	private const string VARIABLE = "GB_IDEMPOTENCY_KEY";

	private readonly ScriptStepsHost _host = new();

	[Fact]
	public async Task RunV1Async_TimeoutAboveTheMaximum_IsRefused()
		=> await AssertRefusedAsync(_host, new ScriptRunRequestV1("fixed", Timeout: TimeSpan.FromHours(1) + TimeSpan.FromSeconds(1)))
			.ConfigureAwait(true);

	[Fact]
	public async Task RunV1Async_TimeoutAtTheMaximum_Runs()
	{
		ScriptRunResultV1 result = await _host.RunAsync(new ScriptRunRequestV1("fixed", Timeout: TimeSpan.FromHours(1))).ConfigureAwait(true);

		Assert.Equal(0, result.ExitCode);
	}

	/// <summary>The system would cut the argument at the null character, so the program would not get what was checked.</summary>
	[Fact]
	public async Task RunV1Async_ArgumentWithANullCharacter_IsRefused()
	{
		StepFailureException failure = await AssertRefusedAsync(_host, new ScriptRunRequestV1("shell", ["exit 0", "a\0b"])).ConfigureAwait(true);

		Assert.Contains("null character", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A pattern that backtracks for ever on some input ends after its timeout.</summary>
	[Fact]
	public async Task RunV1Async_PatternThatTakesTooLong_IsRefused()
	{
		using ScriptStepsHost host = new(static options => options.Commands["words"].ArgumentPattern = "(a|aa)+");
		string argument = new string('a', 64) + "!";

		StepFailureException failure = await AssertRefusedAsync(host, new ScriptRunRequestV1("words", [argument])).ConfigureAwait(true);

		Assert.Contains("took too long", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("aaaa", failure.Message, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("a\0b")]
	public async Task RunV1Async_UnusableVariableValue_IsRefused(string? value)
		=> await AssertRefusedAsync(
			_host,
			new ScriptRunRequestV1("environment", Environment: new Dictionary<string, string> { ["GB_TEST_ALLOWED"] = value! }))
			.ConfigureAwait(true);

	[Theory]
	[InlineData("")]
	[InlineData("  ")]
	[InlineData("a\nb")]
	[InlineData("a\0b")]
	public async Task RunV1Async_UnusableIdempotencyKey_IsRefused(string key)
		=> await AssertRefusedAsync(_host, new ScriptRunRequestV1("fixed") { IdempotencyKey = key }).ConfigureAwait(true);

	[Fact]
	public async Task RunV1Async_SuccessExitCodesNull_IsRefused()
		=> await AssertRefusedAsync(_host, new ScriptRunRequestV1("fixed") { SuccessExitCodes = null! }).ConfigureAwait(true);

	/// <summary>Only the key of a request sets its variable: not the worker, and not a command that lists the name.</summary>
	[Fact]
	public async Task RunV1Async_IdempotencyVariable_ComesFromTheKeyOnly()
	{
		using ScriptStepsHost host = new(static options =>
		{
			options.InheritedEnvironment.Add(VARIABLE);
			options.Commands["environment"].AllowedEnvironment.Add(VARIABLE);
		});
		Environment.SetEnvironmentVariable(VARIABLE, "of the worker");
		try
		{
			ScriptRunResultV1 result = await host.RunAsync(new ScriptRunRequestV1("environment")).ConfigureAwait(true);

			Assert.Empty(ScriptStepsHost.Lines(result.StandardOutput));
			_ = await AssertRefusedAsync(
				host,
				new ScriptRunRequestV1("environment", Environment: new Dictionary<string, string> { [VARIABLE] = "forged" }))
				.ConfigureAwait(true);
		}
		finally
		{
			Environment.SetEnvironmentVariable(VARIABLE, null);
		}
	}

	[Fact]
	public async Task RunV1Async_RequestVariable_WinsOverTheInheritedOne()
	{
		string name = $"GB_TEST_BOTH_{Guid.NewGuid():N}";
		Environment.SetEnvironmentVariable(name, "of the worker");
		using ScriptStepsHost host = new(options =>
		{
			options.InheritedEnvironment.Add(name);
			options.Commands["environment"].AllowedEnvironment.Add(name);
		});

		ScriptRunResultV1 result = await host.RunAsync(
			new ScriptRunRequestV1("environment", Environment: new Dictionary<string, string> { [name] = "of the request" })).ConfigureAwait(true);

		Assert.Equal($"{name}=of the request\n", ScriptStepsHost.Lines(result.StandardOutput));
	}

	/// <summary>Windows takes names that differ in case for one variable, so another case does not slip past the check.</summary>
	[Fact]
	public async Task RunV1Async_IdempotencyVariableInAnotherCase_IsRefused()
	{
		Assert.SkipUnless(OperatingSystem.IsWindows(), "Elsewhere a name in another case is another variable.");
		using ScriptStepsHost host = new(static options => options.Commands["environment"].AllowedEnvironment.Add("gb_idempotency_key"));

		_ = await AssertRefusedAsync(
			host,
			new ScriptRunRequestV1("environment", Environment: new Dictionary<string, string> { ["gb_idempotency_key"] = "forged" }))
			.ConfigureAwait(true);
	}

	/// <summary>The current folder of the worker may be one that a workflow can write to, so a program does not run there.</summary>
	[Fact]
	public async Task RunV1Async_WithoutAWorkingFolder_RunsInTheFolderOfTheProgram()
	{
		ScriptRunResultV1 result = await _host.RunAsync("shell", ScriptStepsHost.Script("pwd -P", "cd")).ConfigureAwait(true);

		if (OperatingSystem.IsWindows())
		{
			// cmd.exe lies in the system folder
			Assert.Equal($"{Environment.SystemDirectory}\n", ScriptStepsHost.Lines(result.StandardOutput), ignoreCase: true);
			return;
		}

		string folder = Directory.ResolveLinkTarget("/bin", returnFinalTarget: true)?.FullName ?? "/bin";
		Assert.Equal($"{folder}\n", result.StandardOutput);
	}

	[Fact]
	public async Task RunV1Async_WorkingFolderThatIsAFile_IsRefused()
	{
		string file = Path.Join(_host.Root, "file");
		await File.WriteAllTextAsync(file, "content", TestContext.Current.CancellationToken).ConfigureAwait(true);

		await AssertRefusedAsync(_host, new ScriptRunRequestV1("fixed", WorkingDirectory: file)).ConfigureAwait(true);
	}

	/// <summary>
	/// Programs write below a working root, so a program there could be replaced: a link in a root that leads out, and a
	/// link outside that leads into one.
	/// </summary>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task RunV1Async_ProgramBelowAWorkingRoot_IsRefused(bool linkInTheRoot)
	{
		string program = string.Empty;
		using ScriptStepsHost host = new(options =>
		{
			string root = options.AllowedWorkingRoots[0];
			program = linkInTheRoot
				? Path.Join(root, "tool")
				: Path.Join(Path.GetDirectoryName(root), "outside", "tool");
			options.Commands["placed"] = ScriptStepsHost.Command(program);
		});
		try
		{
			string inRoot = Path.Join(host.Root, "tool");
			if (linkInTheRoot)
			{
				_ = File.CreateSymbolicLink(inRoot, ScriptStepsHost.Shell);
			}
			else
			{
				await File.WriteAllTextAsync(inRoot, "content", TestContext.Current.CancellationToken).ConfigureAwait(true);
				_ = File.CreateSymbolicLink(program, inRoot);
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			Assert.Skip("This environment does not permit creating symbolic links.");
		}

		StepFailureException failure = await AssertRefusedAsync(host, new ScriptRunRequestV1("placed")).ConfigureAwait(true);

		Assert.Contains("working root", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>A refused and a failed run name the command and the exit code, never what went in or came out.</summary>
	[Fact]
	public async Task RunV1Async_FailureAndLog_RepeatNoInputAndNoOutput()
	{
		RecordingLogger logger = new();
		using ScriptStepsHost host = new(
			static options =>
			{
				options.Commands["shell"].AllowedEnvironment.Add("GB_TEST_ALLOWED");
				options.Commands["words"].AllowStandardInput = true;
			},
			services => services.AddSingleton<ILogger<ScriptSteps>>(logger));
		Dictionary<string, string> variables = new() { ["GB_TEST_ALLOWED"] = "value-secret" };
		// On Windows the further argument joins the command line, where the trailing rem takes it
		string script = ScriptStepsHost.Script("echo out-secret; echo err-secret >&2; exit 3", "echo out-secret& echo err-secret>&2& exit 3& rem");
		ScriptRunRequestV1 failing = new("shell", [script, "argument-secret"], StandardInput: "input-secret", Environment: variables);
		ScriptRunRequestV1 refused = new("words", ["ARGUMENT-SECRET"], StandardInput: "input-secret");

		StepFailureException first = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(failing)).ConfigureAwait(true);
		StepFailureException second = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(refused)).ConfigureAwait(true);

		Assert.Contains("exit code 3", first.Message, StringComparison.Ordinal);
		Assert.Null(first.InnerException);
		Assert.Equal(2, logger.Entries.Count);
		foreach (string text in logger.Entries.Append(first.Message).Append(second.Message))
		{
			Assert.DoesNotContain("secret", text, StringComparison.OrdinalIgnoreCase);
		}
	}

	[Fact]
	public async Task RunV1Async_KeyedRegistration_ReadsItsOwnOptions()
	{
		ServiceCollection services = [];
		services.Configure<ScriptStepOptions>("tenant-a", static options => options.Commands["own"] = ScriptStepsHost.Command(ScriptStepsHost.Shell));
		new RecordingStepWorkerBuilder(services).AddScriptSteps("tenant-a");
		using ServiceProvider provider = services.BuildServiceProvider();

		IScriptSteps steps = provider.GetRequiredKeyedService<IScriptSteps>("tenant-a");
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.RunV1Async(new ScriptRunRequestV1("own", ["one"]), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Refused for its arguments, so the command was found
		Assert.Contains("takes no arguments", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A script named by a fixed argument is run like a program, so it may not lie where programs write: in a root, linked
	/// from a root to outside, or linked from outside into a root.
	/// </summary>
	[Theory]
	[InlineData("inside")]
	[InlineData("linkOut")]
	[InlineData("linkIn")]
	public async Task RunV1Async_FixedArgumentBelowAWorkingRoot_IsRefused(string placed)
	{
		string script = string.Empty;
		using ScriptStepsHost host = new(options =>
		{
			string root = options.AllowedWorkingRoots[0];
			script = placed == "linkIn" ? Path.Join(Path.GetDirectoryName(root), "outside", "script") : Path.Join(root, "script");
			options.Commands["placed"] = ScriptStepsHost.Command(ScriptStepsHost.Shell, script);
		});
		string content = $"printf ran > '{host.Marker}'";
		string target = placed switch
		{
			"linkOut" => Path.Join(host.Outside, "target"),
			"linkIn" => Path.Join(host.Root, "target"),
			_ => script,
		};
		await File.WriteAllTextAsync(target, content, TestContext.Current.CancellationToken).ConfigureAwait(true);
		if (target != script)
		{
			try
			{
				_ = File.CreateSymbolicLink(script, target);
			}
			catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
			{
				Assert.Skip("This environment does not permit creating symbolic links.");
			}
		}

		StepFailureException failure = await AssertRefusedAsync(host, new ScriptRunRequestV1("placed")).ConfigureAwait(true);

		Assert.Contains("working root", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(script, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Every argument here matches, each after much backtracking and well within the time of one match. Together they take
	/// far longer than the one second that all arguments of a request have.
	/// </summary>
	[Fact]
	public async Task RunV1Async_ArgumentsThatTogetherTakeTooLong_AreRefused()
	{
		using ScriptStepsHost host = new(static options => options.Commands["words"].ArgumentPattern = @"(?:(?:a|aa)+!|a+\?)");
		string[] arguments = [.. Enumerable.Repeat(new string('a', 26) + "?", 1000)];

		StepFailureException failure = await AssertRefusedAsync(host, new ScriptRunRequestV1("words", arguments)).ConfigureAwait(true);

		Assert.Contains("took too long", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// A program that refuses to be killed still runs, so the failure must not read as if it never started: that would invite
	/// a second run.
	/// </summary>
	[Fact]
	public async Task RunV1Async_ProgramThatCannotBeEnded_SaysSo()
	{
		ScriptStepOptions options = new();
		options.Commands["fixed"] = ScriptStepsHost.Command(ScriptStepsHost.Shell);
		ScriptSteps steps = new(options) { RunProgram = static (_, _) => Task.FromException<ProcessRunResult>(new ProcessNotEndedException(4711)) };

		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(
			() => steps.RunV1Async(new ScriptRunRequestV1("fixed"), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains("could not be ended", failure.Message, StringComparison.Ordinal);
		Assert.Contains("4711", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("started", failure.Message, StringComparison.Ordinal);
	}

	public void Dispose() => _host.Dispose();

	/// <summary>Runs a request that must fail without the marker program having written its file.</summary>
	private static async Task<StepFailureException> AssertRefusedAsync(ScriptStepsHost host, ScriptRunRequestV1 request)
	{
		StepFailureException failure = await Assert.ThrowsAsync<StepFailureException>(() => host.RunAsync(request)).ConfigureAwait(true);
		Assert.False(File.Exists(host.Marker));
		return failure;
	}
}
