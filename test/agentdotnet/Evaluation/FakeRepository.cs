// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Stands in for git and dotnet: a repository with one source file and one solution filter, and test runs that write the
/// reports the test asks for.
/// </summary>
internal sealed class FakeRepository : ICommandRunner, IDisposable
{
	private readonly string _root = Directory.CreateTempSubdirectory("evaluation").FullName;

	public FakeRepository(params string[] projects)
	{
		Directory.CreateDirectory(Repository);
		string list = string.Join(',', projects.Select(static project => $"\"{project}\""));
		File.WriteAllText(Path.Combine(Repository, "all.slnf"), "{\"solution\":{\"path\":\"all.slnx\",\"projects\":[" + list + "]}}");
	}

	public string Repository => Path.Combine(_root, "repository");

	public string Tree => Path.Combine(_root, "tree");

	public string Truth => Path.Combine(_root, "truth.json");

	public List<string> Commands { get; } = [];

	/// <summary>
	/// Answers one test run from the project and the content of the source file: exit code and result rows.
	/// </summary>
	public Func<string, string, (int ExitCode, (string Name, string Outcome)[] Results)> Test { get; set; } =
		static (_, _) => (0, [("T.Passes", "Passed")]);

	public void Dispose() => Directory.Delete(_root, recursive: true);

	public string WriteFaults(params (string Id, string Text, string Replacement)[] faults)
	{
		string path = Path.Combine(_root, "faults.json");
		string list = string.Join(',', faults.Select(static fault =>
			$$"""{"id":"{{fault.Id}}","file":"A.cs","text":"{{fault.Text}}","replacement":"{{fault.Replacement}}"}"""));
		File.WriteAllText(path, "{\"faults\":[" + list + "]}");
		return path;
	}

	public Task<CommandResult> RunAsync(IReadOnlyList<string> command, string workingDirectory, CancellationToken cancellationToken = default) =>
		Task.FromResult(Answer(command, workingDirectory));

	private CommandResult Answer(IReadOnlyList<string> command, string workingDirectory)
	{
		string line = string.Join(' ', command);
		Commands.Add(line);
		if (line == "git rev-parse --show-toplevel")
		{
			return Result(0, Repository);
		}

		if (line.EndsWith("--git-common-dir", StringComparison.Ordinal))
		{
			return Result(0, Path.Combine(Repository, ".git"));
		}

		if (line == "git rev-parse HEAD")
		{
			return Result(0, "abc123");
		}

		if (line.StartsWith("git worktree add", StringComparison.Ordinal))
		{
			Directory.CreateDirectory(command[^2]);
			File.WriteAllText(Path.Combine(command[^2], "A.cs"), "sound");
			File.Copy(Path.Combine(Repository, "all.slnf"), Path.Combine(command[^2], "all.slnf"));
			return Result(0, null);
		}

		if (line.StartsWith("git worktree remove", StringComparison.Ordinal))
		{
			Directory.Delete(command[^1], recursive: true);
			return Result(0, null);
		}

		List<string> arguments = [.. command];
		string project = arguments[arguments.IndexOf("--project") + 1];
		string results = arguments[arguments.IndexOf("--results-directory") + 1];
		(int exitCode, (string Name, string Outcome)[] rows) = Test(project, File.ReadAllText(Path.Combine(workingDirectory, "A.cs")));
		if (rows.Length > 0)
		{
			Directory.CreateDirectory(results);
			File.WriteAllText(
				Path.Combine(results, "a.trx"),
				$"<TestRun><Results>{string.Concat(rows.Select(static row => $"<UnitTestResult testName=\"{row.Name}\" outcome=\"{row.Outcome}\" />"))}</Results></TestRun>");
		}

		return Result(exitCode, null);
	}

	private static CommandResult Result(int exitCode, string? firstLine) => new(exitCode, TimeSpan.Zero, 0, 0, firstLine);
}
