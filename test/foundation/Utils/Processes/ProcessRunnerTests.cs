// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.ComponentModel;
using System.Text;

namespace GoldBull.Utils.Processes;

/// <summary>Tests what <see cref="ProcessRunner"/> hands to a program and what it gets back.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ProcessRunnerTests : IDisposable
{
	private readonly ProcessRunnerTestScripts _scripts = new();

	/// <summary>Verifies that each argument reaches the program as it is: no shell reads the command line.</summary>
	[Fact]
	public async Task RunAsync_Arguments_ArriveUnchanged()
	{
		string[] arguments = ["two words", "a;b", "$(echo x)", "&", "it's", "*"];

		ProcessRunResult result = await RunAsync(_scripts.Script(
			"""printf '%s\n' "$@" """,
			"""$args | ForEach-Object { [Console]::Out.Write($_ + "`n") }""",
			arguments)).ConfigureAwait(true);

		Assert.Equal(0, result.ExitCode);
		Assert.Equal(arguments, result.StandardOutput.Split('\n', StringSplitOptions.RemoveEmptyEntries));
		Assert.False(result.Truncated);
		Assert.False(result.TimedOut);
		Assert.Equal(ProcessStop.None, result.Stop);
		Assert.True(result.Duration > TimeSpan.Zero);
	}

	/// <summary>Verifies that the program gets the given variables and none of this process.</summary>
	[Fact]
	public async Task RunAsync_Environment_IsOnlyTheGivenOne()
	{
		bool windows = OperatingSystem.IsWindows();
		Environment.SetEnvironmentVariable("RUNNER_TEST_PARENT_ONLY", "parent");
		Dictionary<string, string> environment = new() { ["RUNNER_TEST_GIVEN"] = "child value" };
		if (windows)
		{
			environment["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")!;
		}

		ProcessRunResult result = await RunAsync(new ProcessRunRequest
		{
			FileName = windows ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/usr/bin/env",
			Arguments = windows ? ["/d", "/c", "set"] : [],
			Environment = environment,
			Timeout = TimeSpan.FromMinutes(1),
		}).ConfigureAwait(true);

		string[] lines = result.StandardOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
		Assert.Contains("RUNNER_TEST_GIVEN=child value", lines);
		Assert.DoesNotContain(lines, static line => line.StartsWith("RUNNER_TEST_PARENT_ONLY=", StringComparison.Ordinal));
		if (!windows)
		{
			Assert.Single(lines);
		}
	}

	/// <summary>Verifies that the input is written and then closed.</summary>
	/// <param name="input">The input, or <see langword="null"/> for none.</param>
	[Theory]
	[InlineData(null)]
	[InlineData("first\nsecond")]
	public async Task RunAsync_StandardInput_IsWrittenAndClosed(string? input)
	{
		ProcessRunResult result = await RunAsync(_scripts.Script("cat", "[Console]::Out.Write([Console]::In.ReadToEnd())", standardInput: input))
			.ConfigureAwait(true);

		Assert.Equal(input ?? string.Empty, result.StandardOutput);
	}

	/// <summary>Verifies that a program that does not read a large input still ends the run normally.</summary>
	[Fact]
	public async Task RunAsync_ProgramIgnoresItsInput_Ends()
	{
		ProcessRunResult result = await RunAsync(_scripts.Script("exit 0", "exit 0", standardInput: new string('x', 4_000_000))).ConfigureAwait(true);

		Assert.Equal(0, result.ExitCode);
		Assert.False(result.TimedOut);
	}

	/// <summary>Verifies that the exit code and both outputs come back, and that a failure code is no exception.</summary>
	[Fact]
	public async Task RunAsync_FailingProgram_ReturnsItsCodeAndOutputs()
	{
		ProcessRunResult result = await RunAsync(_scripts.Script(
			"printf out; printf err >&2; exit 3",
			"[Console]::Out.Write('out'); [Console]::Error.Write('err'); exit 3")).ConfigureAwait(true);

		Assert.Equal(3, result.ExitCode);
		Assert.Equal("out", result.StandardOutput);
		Assert.Equal("err", result.StandardError);
	}

	/// <summary>Verifies that the program runs in the given directory.</summary>
	[Fact]
	public async Task RunAsync_WorkingDirectory_IsUsed()
	{
		string directory = Directory.CreateDirectory(Path.Combine(_scripts.Directory, "work")).FullName;

		ProcessRunResult result = await RunAsync(_scripts.Script("pwd", "[Console]::Out.Write((Get-Location).ProviderPath)", workingDirectory: directory))
			.ConfigureAwait(true);

		Assert.EndsWith("work", result.StandardOutput.TrimEnd(), StringComparison.Ordinal);
	}

	/// <summary>Verifies that each output keeps no more than the limit while the program still runs to its end.</summary>
	[Fact]
	public async Task RunAsync_OutputPastTheLimit_IsCutAndMarked()
	{
		ProcessRunResult result = await RunAsync(_scripts.Script(
			"head -c 1000000 /dev/zero | tr '\\0' x; head -c 1000000 /dev/zero | tr '\\0' y >&2; exit 7",
			"[Console]::Out.Write('x' * 1000000); [Console]::Error.Write('y' * 1000000); exit 7",
			maxOutputLength: 5)).ConfigureAwait(true);

		Assert.Equal(7, result.ExitCode);
		Assert.Equal("xxxxx", result.StandardOutput);
		Assert.Equal("yyyyy", result.StandardError);
		Assert.True(result.Truncated);
	}

	/// <summary>Verifies that output of exactly the limit is not marked, and that UTF-8 is decoded.</summary>
	[Fact]
	public async Task RunAsync_OutputOfExactlyTheLimit_IsNotMarked()
	{
		ProcessRunResult result = await RunAsync(_scripts.Script(
			"printf '\\303\\251\\342\\202\\254'",
			"$o = [Console]::OpenStandardOutput(); $o.Write([byte[]](0xC3,0xA9,0xE2,0x82,0xAC), 0, 5)",
			maxOutputLength: 2)).ConfigureAwait(true);

		Assert.Equal("\u00e9\u20ac", result.StandardOutput);
		Assert.False(result.Truncated);
	}

	/// <summary>Verifies that the limit never leaves half of a character pair.</summary>
	[Fact]
	public async Task RunAsync_LimitInsideACharacterPair_KeepsNeitherHalf()
	{
		ProcessRunResult result = await RunAsync(_scripts.Script(
			"printf 'a\\360\\237\\230\\200'",
			"$o = [Console]::OpenStandardOutput(); $o.Write([byte[]](0x61,0xF0,0x9F,0x98,0x80), 0, 5)",
			maxOutputLength: 2)).ConfigureAwait(true);

		Assert.Equal("a", result.StandardOutput);
		Assert.True(result.Truncated);
	}

	/// <summary>Verifies that the standard output goes to the target stream as bytes, up to its own limit.</summary>
	/// <param name="limit">The limit of the stream.</param>
	/// <param name="expected">The number of bytes the stream gets.</param>
	/// <param name="truncated">Whether the result is marked.</param>
	[Theory]
	[InlineData(200_000, 100_000, false)]
	[InlineData(100_000, 100_000, false)]
	[InlineData(10, 10, true)]
	[InlineData(0, 0, true)]
	public async Task RunAsync_StandardOutputTarget_TakesTheBytesUpToItsLimit(long limit, int expected, bool truncated)
	{
		using MemoryStream target = new();

		ProcessRunResult result = await RunAsync(_scripts.Script(
			"head -c 100000 /dev/zero",
			"$o = [Console]::OpenStandardOutput(); $b = New-Object byte[] 100000; $o.Write($b, 0, $b.Length)",
			maxOutputLength: 1,
			target: target,
			maxTargetBytes: limit)).ConfigureAwait(true);

		Assert.Equal(expected, target.Length);
		Assert.Empty(result.StandardOutput);
		Assert.Equal(truncated, result.Truncated);
		Assert.Equal(0, result.ExitCode);
	}

	/// <summary>Verifies that a target that cannot be written ends the program and fails the run.</summary>
	[Fact]
	public async Task RunAsync_TargetFails_StopsTheProgramAndThrows()
	{
		string processes = Path.Combine(_scripts.Directory, "pids");
		using MemoryStream target = new(new byte[1], writable: false);

		await Assert.ThrowsAsync<NotSupportedException>(() => RunAsync(_scripts.Script(
			"""echo $$ > "$1.tmp"; mv "$1.tmp" "$1"; printf data; exec sleep 60""",
			"""Set-Content -Path $args[0] -Value $PID; [Console]::Out.Write('data'); Start-Sleep 60""",
			[processes],
			target: target))).ConfigureAwait(true);

		await ProcessRunnerTestScripts.AssertEndedAsync(
			await ProcessRunnerTestScripts.ReadProcessIdsAsync(processes, TestContext.Current.CancellationToken).ConfigureAwait(true),
			TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	/// <summary>Verifies that batch files are refused however their name is written, since Windows runs them with a shell.</summary>
	/// <param name="name">The file name.</param>
	[Theory]
	[InlineData("tool.bat")]
	[InlineData("tool.cmd")]
	[InlineData("TOOL.CMD")]
	[InlineData("tool.cmd.")]
	[InlineData("tool.bat ")]
	[InlineData("tool.cmd . .")]
	[InlineData("tool.cmd/.")]
	public async Task RunAsync_CommandScript_IsRefused(string name)
	{
		ArgumentException exception = await Assert.ThrowsAsync<ArgumentException>(() => RunAsync(new ProcessRunRequest
		{
			FileName = Path.Combine(_scripts.Directory, name),
			Timeout = TimeSpan.FromMinutes(1),
		})).ConfigureAwait(true);

		Assert.Contains("shell", exception.Message, StringComparison.Ordinal);
	}

	/// <summary>Verifies that a request that cannot mean what it says is refused.</summary>
	/// <param name="fault">What is wrong with the request.</param>
	[Theory]
	[InlineData("relative file name")]
	[InlineData("relative working directory")]
	[InlineData("null character in an argument")]
	[InlineData("equals sign in a variable name")]
	[InlineData("empty variable name")]
	[InlineData("null character in a variable")]
	[InlineData("zero timeout")]
	[InlineData("negative timeout")]
	[InlineData("timeout too long")]
	[InlineData("negative output limit")]
	[InlineData("negative target limit")]
	[InlineData("negative grace period")]
	[InlineData("grace period too long")]
	public async Task RunAsync_BadRequest_IsRefused(string fault)
	{
		string program = OperatingSystem.IsWindows() ? Path.Combine(Environment.SystemDirectory, "cmd.exe") : "/bin/sh";
		ProcessRunRequest request = new()
		{
			FileName = fault == "relative file name" ? "sh" : program,
			WorkingDirectory = fault == "relative working directory" ? "work" : null,
			Arguments = fault == "null character in an argument" ? ["a\0b"] : [],
			Environment = fault switch
			{
				"equals sign in a variable name" => new Dictionary<string, string> { ["A=B"] = "c" },
				"empty variable name" => new Dictionary<string, string> { [string.Empty] = "c" },
				"null character in a variable" => new Dictionary<string, string> { ["A"] = "b\0c" },
				_ => new Dictionary<string, string>(),
			},
			Timeout = fault switch
			{
				"zero timeout" => TimeSpan.Zero,
				"negative timeout" => TimeSpan.FromSeconds(-5),
				"timeout too long" => TimeSpan.FromDays(100),
				_ => TimeSpan.FromMinutes(1),
			},
			MaxOutputLength = fault == "negative output limit" ? -1 : 1,
			MaxStandardOutputBytes = fault == "negative target limit" ? -1 : 1,
			StopGracePeriod = fault switch
			{
				"negative grace period" => TimeSpan.FromSeconds(-1),
				"grace period too long" => TimeSpan.FromDays(100),
				_ => TimeSpan.Zero,
			},
		};

		await Assert.ThrowsAnyAsync<ArgumentException>(() => RunAsync(request)).ConfigureAwait(true);
	}

	/// <summary>Verifies that a program that does not exist fails the start.</summary>
	[Fact]
	public async Task RunAsync_MissingProgram_Throws()
	{
		await Assert.ThrowsAsync<Win32Exception>(() => RunAsync(new ProcessRunRequest
		{
			FileName = Path.Combine(_scripts.Directory, "missing"),
			Timeout = TimeSpan.FromMinutes(1),
		})).ConfigureAwait(true);
	}

	/// <inheritdoc/>
	public void Dispose() => _scripts.Dispose();

	private static Task<ProcessRunResult> RunAsync(ProcessRunRequest request)
		=> ProcessRunner.RunAsync(request, TestContext.Current.CancellationToken);
}
