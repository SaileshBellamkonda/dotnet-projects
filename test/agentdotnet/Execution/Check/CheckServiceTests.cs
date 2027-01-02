// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.AgentDotNet.Execution.Build;
using GoldBull.AgentDotNet.Execution.Changes;
using GoldBull.AgentDotNet.Execution.Diagnostics;

namespace GoldBull.AgentDotNet.Execution.Check;

/// <summary>
/// Tests for <see cref="CheckService"/> on a small solution without package references.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CheckServiceTests : IAsyncLifetime
{
	private const string PROJECT = """<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>""";

	private readonly FakeProgram _fake = new();
	private TemporaryRepository _repository = null!;

	public async ValueTask InitializeAsync()
	{
		_repository = await TemporaryRepository.CreateAsync().ConfigureAwait(false);
		_repository.WriteFile("bin/\nobj/\n", ".gitignore");
		_repository.WriteFile("<Project />", "Directory.Build.props");
		_repository.WriteFile("<Project />", "Directory.Build.targets");
		_repository.WriteFile("""<Solution><Project Path="Lib/Lib.csproj" /><Project Path="Other/Other.csproj" /></Solution>""", "Sample.slnx");
		_repository.WriteFile(PROJECT, "Lib", "Lib.csproj");
		_repository.WriteFile("public static class LibType { }\n", "Lib", "Code.cs");
		_repository.WriteFile(PROJECT, "Other", "Other.csproj");
		_repository.WriteFile("public static class OtherType { }\n", "Other", "Code.cs");
		await _repository.CommitAllAsync().ConfigureAwait(false);
	}

	public ValueTask DisposeAsync()
	{
		_repository.Dispose();
		_fake.Dispose();
		return ValueTask.CompletedTask;
	}

	[Fact]
	public async Task CheckAsync_HarmlessChange_IsCleanAndAnErrorIsAFinding()
	{
		_repository.WriteFile("public static class LibType { } // changed\n", "Lib", "Code.cs");

		CheckReport clean = await CheckAsync();

		Assert.Equal(CheckOutcome.Clean, clean.Diagnostics.Outcome);
		Assert.Equal(1, clean.CheckedProjects);

		_repository.WriteFile("public static class LibType { public static int Broken() => missing; }\n", "Lib", "Code.cs");

		CheckReport findings = await CheckAsync();

		Assert.Equal(CheckOutcome.Findings, findings.Diagnostics.Outcome);
		DiagnosticGroup group = Assert.Single(findings.Diagnostics.Groups, static group => group.Severity == BuildSeverity.Error);
		Assert.Equal("CS0103", group.Id);
	}

	[Fact]
	public async Task CheckAsync_BuildThatWritesNoSarifLog_IsUnknown()
	{
		_repository.WriteFile("public static class LibType { } // changed\n", "Lib", "Code.cs");

		CheckReport report = await CheckAsync(_fake.Write("exit 0", "exit /b 0"));

		Assert.Equal(CheckOutcome.Unknown, report.Diagnostics.Outcome);
		_ = Assert.Single(report.Diagnostics.Problems);
	}

	[Fact]
	public async Task CheckAsync_BuildThatCouldNotRun_IsNotRun()
	{
		_repository.WriteFile("public static class LibType { } // changed\n", "Lib", "Code.cs");

		CheckReport report = await CheckAsync(_fake.Write("exit 75", "exit /b 75"));

		Assert.Equal(CheckOutcome.NotRun, report.Diagnostics.Outcome);
	}

	[Fact]
	public async Task CheckAsync_NothingChanged_IsCleanWithoutABuild()
	{
		CheckReport report = await CheckAsync(_fake.Write("exit 1", "exit /b 1"));

		Assert.Equal(CheckOutcome.Clean, report.Diagnostics.Outcome);
		Assert.Equal(0, report.CheckedProjects);
		Assert.Null(report.LogPath);
	}

	[Fact]
	public async Task CheckAsync_FileInNoProject_IsCleanAndSaysThatItWasNotChecked()
	{
		_repository.WriteFile("notes\n", "notes.txt");

		CheckReport report = await CheckAsync(_fake.Write("exit 1", "exit /b 1"));

		Assert.Equal(CheckOutcome.Clean, report.Diagnostics.Outcome);
		Assert.Contains("1 changed file belongs to no project and was not checked.", report.Diagnostics.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CheckAsync_NewProjectOutsideTheSolution_IsUnknown()
	{
		_repository.WriteFile(PROJECT, "New", "New.csproj");

		CheckReport report = await CheckAsync(_fake.Write("exit 1", "exit /b 1"));

		Assert.Equal(CheckOutcome.Unknown, report.Diagnostics.Outcome);
		Assert.Contains("not in the solution", Assert.Single(report.Diagnostics.Problems).Detail, StringComparison.Ordinal);
		Assert.Empty(report.UnownedFiles);
	}

	[Fact]
	public async Task CheckAsync_FileNameWithALineBreak_IsListedOnOneLine()
	{
		Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows allows no line break in a file name.");
		_repository.WriteFile("notes\n", "a\nclean.txt");

		CheckReport report = await CheckAsync(_fake.Write("exit 1", "exit /b 1"));

		Assert.DoesNotContain('\n', Assert.Single(report.UnownedFiles));
	}

	[Fact]
	public async Task CheckAsync_BuildWideFile_ChecksEveryProject()
	{
		_repository.WriteFile("root = true\n", ".editorconfig");

		CheckReport report = await CheckAsync(_fake.Write("exit 0", "exit /b 0"));

		Assert.Equal(2, report.CheckedProjects);
		Assert.Empty(report.UnownedFiles);
	}

	[Fact]
	public async Task CheckAsync_ProjectThatCannotBeLoaded_IsNeverClean()
	{
		_repository.WriteFile("<Project", "Other", "Other.csproj");
		await _repository.CommitAllAsync();

		CheckReport report = await CheckAsync();

		Assert.Equal(CheckOutcome.Unknown, report.Diagnostics.Outcome);
		_ = Assert.Single(report.Diagnostics.Problems);
	}

	[Fact]
	public async Task CheckAsync_SolutionOutsideTheWorkspace_IsRefused()
	{
		string outside = _fake.File("Outside.slnx");
		await File.WriteAllTextAsync(outside, "<Solution />", TestContext.Current.CancellationToken);

		CheckReport report = await new CheckService().CheckAsync(
			new CheckRequest { Directory = _repository.Root, SolutionPath = outside },
			TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.NotRun, report.Diagnostics.Outcome);
		Assert.Contains("outside the workspace", report.Diagnostics.Detail, StringComparison.Ordinal);
	}

	[Fact]
	public async Task CheckAsync_NoRepository_IsNotRun()
	{
		CheckReport report = await new CheckService().CheckAsync(new CheckRequest { Directory = _fake.Folder }, TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.NotRun, report.Diagnostics.Outcome);
	}

	[Fact]
	public async Task CheckAsync_WorkTreeInUse_WaitsWithoutWritingAndThenChecksTheCurrentTree()
	{
		_repository.WriteFile("public static class LibType { } // changed\n", "Lib", "Code.cs");
		TaskCompletionSource waiting = new(TaskCreationOptions.RunContinuationsAsynchronously);
		CheckRequest request = new()
		{
			Directory = _repository.Root,
			StateFolder = _fake.File("state"),
			Settings = new ExecutionSettings
			{
				CommandPrefix = _fake.Write("exit 0", "exit /b 0"),
				Notice = _ => waiting.TrySetResult(),
			},
		};
		Task<CheckReport> check;
		using (WorkTreeLock held = await WorkTreeLock.AcquireAsync(_repository.Root, new ExecutionSettings(), TestContext.Current.CancellationToken).ConfigureAwait(true))
		{
			Assert.Null(held.Failure);
			check = new CheckService().CheckAsync(request, TestContext.Current.CancellationToken);

			await waiting.Task.WaitAsync(TimeSpan.FromMinutes(1), TestContext.Current.CancellationToken);

			Assert.False(check.IsCompleted);
			Assert.False(Directory.Exists(_fake.File("state")));
			_repository.WriteFile("public static class OtherType { } // changed\n", "Other", "Code.cs");
		}

		Assert.Equal(2, (await check.ConfigureAwait(true)).CheckedProjects);
	}

	[Fact]
	public async Task CheckAsync_WorkTreeStillInUseAfterTheWait_IsNotRun()
	{
		_repository.WriteFile("public static class LibType { } // changed\n", "Lib", "Code.cs");
		using WorkTreeLock held = await WorkTreeLock.AcquireAsync(_repository.Root, new ExecutionSettings(), TestContext.Current.CancellationToken);

		CheckReport report = await new CheckService().CheckAsync(
			new CheckRequest
			{
				Directory = _repository.Root,
				StateFolder = _fake.File("state"),
				Settings = new ExecutionSettings { LockWait = TimeSpan.Zero },
			},
			TestContext.Current.CancellationToken);

		Assert.Equal(CheckOutcome.NotRun, report.Diagnostics.Outcome);
		Assert.Contains("still working on this work tree", report.Diagnostics.Detail, StringComparison.Ordinal);
		Assert.False(Directory.Exists(_fake.File("state")));
	}

	private Task<CheckReport> CheckAsync(IReadOnlyList<string>? prefix = null)
	{
		CheckRequest request = new()
		{
			Directory = _repository.Root,
			StateFolder = _fake.File("state"),
			Settings = new ExecutionSettings { CommandPrefix = prefix ?? [], MaxParallelism = 2 },
		};
		return new CheckService().CheckAsync(request, TestContext.Current.CancellationToken);
	}
}
