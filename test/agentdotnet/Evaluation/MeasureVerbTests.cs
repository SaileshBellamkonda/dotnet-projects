// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Covers the <c>measure</c> verb with a fake command.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MeasureVerbTests : IDisposable
{
	private readonly StringWriter _output = new();

	private readonly StringWriter _error = new();

	public void Dispose()
	{
		_output.Dispose();
		_error.Dispose();
	}

	[Fact]
	public async Task Run_ShouldRecordTheMeasurementOfTheCommandAsJson()
	{
		FakeCommandRunner runner = new(static _ => new CommandResult(0, TimeSpan.FromSeconds(2.5), 120, 4, null));

		int exitCode = await RunAsync(runner, "--configuration", "ReleaseLocal", "--", "fake", "one");

		Assert.Equal(0, exitCode);
		using JsonDocument json = JsonDocument.Parse(_output.ToString());
		JsonElement root = json.RootElement;
		Assert.Equal("command", root.GetProperty("scenario").GetString());
		Assert.Equal(["fake", "one"], root.GetProperty("command").EnumerateArray().Select(static item => item.GetString()));
		Assert.Equal(0, root.GetProperty("exitCode").GetInt32());
		Assert.Equal(2.5, root.GetProperty("seconds").GetDouble());
		Assert.Equal(120, root.GetProperty("outputBytes").GetInt64());
		Assert.Equal(4, root.GetProperty("outputLines").GetInt64());
		Assert.Equal(Environment.MachineName, root.GetProperty("machine").GetString());
		Assert.Equal("abc123", root.GetProperty("commit").GetString());
		Assert.Equal("ReleaseLocal", root.GetProperty("configuration").GetString());
	}

	[Fact]
	public async Task Run_ShouldPutThePrefixBeforeEveryBuildButNotBeforeGit()
	{
		FakeCommandRunner runner = new(static _ => new CommandResult(0, TimeSpan.Zero, 0, 0, null));

		await RunAsync(runner, "--prefix", "gate", "--prefix", "--", "--scenario", "unchanged-build", "--target", "a.csproj");

		Assert.Equal(
			["git rev-parse HEAD", "gate -- dotnet build a.csproj -c Debug", "gate -- dotnet build a.csproj -c Debug"],
			runner.Commands);
		using JsonDocument json = JsonDocument.Parse(_output.ToString());
		Assert.Equal(["gate", "--"], json.RootElement.GetProperty("prefix").EnumerateArray().Select(static item => item.GetString()));
		Assert.Equal(
			["dotnet", "build", "a.csproj", "-c", "Debug"],
			json.RootElement.GetProperty("command").EnumerateArray().Select(static item => item.GetString()));
	}

	[Theory]
	[InlineData("clean-build", "dotnet build a.csproj -c Debug --no-incremental", 0)]
	[InlineData("unchanged-build", "dotnet build a.csproj -c Debug", 1)]
	[InlineData("test-project", "dotnet test --project a.csproj -c Debug", 1)]
	public async Task Run_ShouldPrepareAndMeasureTheScenario(string scenario, string measured, int preparations)
	{
		FakeCommandRunner runner = new(static _ => new CommandResult(0, TimeSpan.Zero, 0, 0, null));

		int exitCode = await RunAsync(runner, "--scenario", scenario, "--target", "a.csproj");

		Assert.Equal(0, exitCode);
		Assert.Equal(measured, runner.Commands[^1]);
		Assert.Equal(preparations + 2, runner.Commands.Count);
	}

	[Fact]
	public async Task Run_ShouldChangeOneFileForTheMeasuredBuildOnlyAndRestoreIt()
	{
		string directory = Directory.CreateTempSubdirectory("evaluation").FullName;
		try
		{
			string file = Path.Combine(directory, "A.cs");
			await File.WriteAllTextAsync(file, "class A;", TestContext.Current.CancellationToken);
			List<string> seen = [];
			FakeCommandRunner runner = new(_ =>
			{
				seen.Add(File.ReadAllText(file));
				return new CommandResult(0, TimeSpan.Zero, 0, 0, null);
			});

			int exitCode = await RunAsync(runner, "--directory", directory, "--scenario", "one-file-change", "--target", "a.csproj", "--file", "A.cs");

			Assert.Equal(0, exitCode);
			Assert.Equal(2, seen.Count);
			Assert.Equal("class A;", seen[0]);
			Assert.NotEqual("class A;", seen[1]);
			Assert.Equal("class A;", await File.ReadAllTextAsync(file, TestContext.Current.CancellationToken));
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[Fact]
	public async Task Run_ShouldRecordNothingWhenThePreparationFails()
	{
		FakeCommandRunner runner = new(static _ => new CommandResult(1, TimeSpan.Zero, 0, 0, null));

		int exitCode = await RunAsync(runner, "--scenario", "unchanged-build", "--target", "a.csproj");

		Assert.Equal(2, exitCode);
		Assert.Empty(_output.ToString());
		Assert.NotEmpty(_error.ToString());
	}

	[Fact]
	public async Task Run_ShouldRecordAFailedCommandAndSayItFailed()
	{
		FakeCommandRunner runner = new(static _ => new CommandResult(75, TimeSpan.Zero, 0, 0, null));

		int exitCode = await RunAsync(runner, "--", "fake");

		Assert.Equal(3, exitCode);
		using JsonDocument json = JsonDocument.Parse(_output.ToString());
		Assert.Equal(75, json.RootElement.GetProperty("exitCode").GetInt32());
	}

	[Fact]
	public async Task Run_ShouldAppendOneLinePerMeasurementToTheOutputFile()
	{
		string directory = Directory.CreateTempSubdirectory("evaluation").FullName;
		try
		{
			FakeCommandRunner runner = new(static _ => new CommandResult(0, TimeSpan.Zero, 0, 0, null));

			await RunAsync(runner, "--directory", directory, "--output", "runs.jsonl", "--", "fake");
			await RunAsync(runner, "--directory", directory, "--output", "runs.jsonl", "--", "fake");

			string[] lines = await File.ReadAllLinesAsync(Path.Combine(directory, "runs.jsonl"), TestContext.Current.CancellationToken);
			Assert.Equal(2, lines.Length);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}

	[Theory]
	[InlineData]
	[InlineData("--unknown")]
	[InlineData("--prefix")]
	[InlineData("--")]
	[InlineData("--scenario", "clean-build")]
	[InlineData("--scenario", "nothing", "--target", "a.csproj")]
	[InlineData("--scenario", "one-file-change", "--target", "a.csproj")]
	[InlineData("--scenario", "one-file-change", "--target", "a.csproj", "--file", "notes.txt")]
	[InlineData("--scenario", "one-file-change", "--target", "a.csproj", "--file", "Missing.cs")]
	[InlineData("--scenario", "clean-build", "--target", "a.csproj", "--", "fake")]
	public async Task Run_ShouldRejectBadArgumentsAndRunNothing(params string[] arguments)
	{
		FakeCommandRunner runner = new(static _ => new CommandResult(0, TimeSpan.Zero, 0, 0, null));

		int exitCode = await RunAsync(runner, arguments);

		Assert.Equal(1, exitCode);
		Assert.Empty(runner.Commands);
		Assert.NotEmpty(_error.ToString());
	}

	private Task<int> RunAsync(ICommandRunner runner, params string[] arguments) =>
		MeasureVerb.RunAsync(arguments, runner, _output, _error, TestContext.Current.CancellationToken);
}
