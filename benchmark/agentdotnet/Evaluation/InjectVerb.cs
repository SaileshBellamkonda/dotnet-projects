// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Evaluation;

/// <summary>
/// Applies each fault in a scratch worktree, runs the tests and records what fails that did not fail before.
/// </summary>
internal static class InjectVerb
{
	/// <summary>
	/// The help text.
	/// </summary>
	public const string USAGE = """
		Usage:
		inject --faults <faults.json> --solution <filter.slnf> --output <truth.json> [options]
		--fault <id>            run only this fault; repeat for each one
		--prefix <argument>     argument put before every test run; repeat for each one
		--exclude-trait <trait> tier left out, Category=ContainerLab by default; repeat for each one
		--configuration <name>  build configuration, Debug by default
		--worktree <path>       where the scratch worktree goes, outside the repository
		--directory <path>      the repository, the current directory by default
		""";

	private const int SUCCEEDED = 0;

	private const int BAD_ARGUMENTS = 1;

	private const int NOT_MEASURED = 2;

	/// <summary>
	/// Runs the verb.
	/// </summary>
	/// <param name="arguments">The arguments after the verb.</param>
	/// <param name="runner">Runs git and the tests.</param>
	/// <param name="output">Receives one line of progress per run.</param>
	/// <param name="error">Receives what went wrong.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns 0 when every fault was run, 1 for bad arguments, and 2 when a run was not
	/// possible.
	/// </returns>
	public static async Task<int> RunAsync(
		IReadOnlyList<string> arguments,
		ICommandRunner runner,
		TextWriter output,
		TextWriter error,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(runner);
		ArgumentNullException.ThrowIfNull(output);
		ArgumentNullException.ThrowIfNull(error);

		try
		{
			ArgumentReader options = new(
				arguments,
				"--faults", "--solution", "--output", "--fault", "--prefix", "--exclude-trait", "--configuration", "--worktree", "--directory");
			string directory = Path.GetFullPath(options.Last("--directory") ?? ".");
			string solution = options.Required("--solution");
			string truthFile = Path.GetFullPath(options.Required("--output"), directory);
			IReadOnlyList<Fault> faults = await ReadFaultsAsync(
				Path.GetFullPath(options.Required("--faults"), directory), options.All("--fault"), cancellationToken).ConfigureAwait(false);
			IReadOnlyList<string> excluded = options.All("--exclude-trait") is { Count: > 0 } given ? given : ["Category=ContainerLab"];
			SolutionTestRun tests = new(runner, options.All("--prefix"), options.Last("--configuration") ?? "Debug", excluded);

			string top = await GitAsync(runner, directory, cancellationToken, "rev-parse", "--show-toplevel").ConfigureAwait(false);
			string gitDirectory = await GitAsync(runner, directory, cancellationToken, "rev-parse", "--path-format=absolute", "--git-common-dir")
				.ConfigureAwait(false);
			string commit = await GitAsync(runner, directory, cancellationToken, "rev-parse", "HEAD").ConfigureAwait(false);

			string tree = options.Last("--worktree") is { } path
				? Path.GetFullPath(path, directory)
				: Path.Combine(Directory.CreateTempSubdirectory("agentdotnet-faults").FullName, "tree");
			// A worktree of a worktree lies beside it, so the main checkout is judged as well.
			if (PathScope.Contains(Path.GetFullPath(top), tree)
				|| PathScope.Contains(Path.GetDirectoryName(Path.GetFullPath(gitDirectory))!, tree))
			{
				throw new ArgumentException($"The scratch worktree '{tree}' lies inside the repository.");
			}

			await RunGitAsync(runner, directory, cancellationToken, "worktree", "add", "--detach", tree, commit).ConfigureAwait(false);
			try
			{
				// Every fault must fit before hours are spent on the first one.
				foreach (Fault fault in faults)
				{
					byte[] original = FaultInjector.Apply(tree, fault);
					await File.WriteAllBytesAsync(Path.GetFullPath(fault.File, tree), original, cancellationToken).ConfigureAwait(false);
				}

				IReadOnlyList<string> projects = SolutionTestRun.ReadTestProjects(Path.GetFullPath(solution, tree));
				string results = Directory.CreateTempSubdirectory("agentdotnet-trx").FullName;
				await output.WriteLineAsync($"Reports: {results}").ConfigureAwait(false);
				RunResult baseline = await tests.RunAsync(tree, projects, Path.Combine(results, "baseline"), cancellationToken)
					.ConfigureAwait(false);
				List<FaultResult> done = [];
				TruthSet truth = new()
				{
					Commit = commit,
					Solution = solution,
					ExcludedTraits = excluded,
					Baseline = baseline,
					Faults = done,
				};
				await WriteAsync(truthFile, truth, cancellationToken).ConfigureAwait(false);

				foreach (Fault fault in faults)
				{
					byte[] original = FaultInjector.Apply(tree, fault);
					RunResult result;
					try
					{
						result = await tests.RunAsync(tree, projects, Path.Combine(results, "fault-" + fault.Id), cancellationToken).ConfigureAwait(false);
					}
					finally
					{
						await File.WriteAllBytesAsync(Path.GetFullPath(fault.File, tree), original, CancellationToken.None).ConfigureAwait(false);
					}

					done.Add(new FaultResult { Id = fault.Id, File = fault.File, Result = Subtract(result, baseline) });
					await WriteAsync(truthFile, truth, cancellationToken).ConfigureAwait(false);
					await output.WriteLineAsync(
						$"{fault.Id}: {done[^1].Result.FailedTests.Count} failed tests, {done[^1].Result.BrokenProjects.Count} broken projects")
						.ConfigureAwait(false);
				}
			}
			finally
			{
				// Not cancellable: an interrupted run must not leave the worktree registered.
				await RunGitAsync(runner, directory, CancellationToken.None, "worktree", "remove", "--force", tree).ConfigureAwait(false);
			}

			return SUCCEEDED;
		}
		catch (ArgumentException exception)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			await error.WriteLineAsync(USAGE).ConfigureAwait(false);
			return BAD_ARGUMENTS;
		}
		catch (Exception exception) when (exception is InvalidOperationException or InvalidDataException or IOException or JsonException)
		{
			await error.WriteLineAsync(exception.Message).ConfigureAwait(false);
			return NOT_MEASURED;
		}
	}

	private static async Task<IReadOnlyList<Fault>> ReadFaultsAsync(
		string path,
		IReadOnlyList<string> wanted,
		CancellationToken cancellationToken)
	{
		if (!File.Exists(path))
		{
			throw new ArgumentException($"There is no fault file '{path}'.");
		}

		FaultSet? set;
		FileStream stream = File.OpenRead(path);
		await using (stream.ConfigureAwait(false))
		{
			set = await JsonSerializer.DeserializeAsync(stream, EvaluationJsonContext.Default.FaultSet, cancellationToken).ConfigureAwait(false);
		}

		IReadOnlyList<Fault> faults = set?.Faults ?? [];
		if (faults.Count == 0 || faults.DistinctBy(static fault => fault.Id).Count() != faults.Count)
		{
			throw new ArgumentException("The fault file needs at least one fault, and each id once.");
		}

		if (wanted.Count == 0)
		{
			return faults;
		}

		return wanted.Except(faults.Select(static fault => fault.Id)).FirstOrDefault() is { } unknown
			? throw new ArgumentException($"There is no fault '{unknown}'.")
			: [.. faults.Where(fault => wanted.Contains(fault.Id))];
	}

	private static RunResult Subtract(RunResult run, RunResult baseline) => new()
	{
		FailedTests = [.. run.FailedTests.Except(baseline.FailedTests)],
		BrokenProjects = [.. run.BrokenProjects.Except(baseline.BrokenProjects)],

		// A project broken before the fault cannot show what the fault does to it.
		NotRunProjects = [.. run.NotRunProjects.Union(baseline.BrokenProjects)],
		SkippedTests = run.SkippedTests,
	};

	private static Task WriteAsync(string path, TruthSet truth, CancellationToken cancellationToken) =>
		File.WriteAllTextAsync(path, JsonSerializer.Serialize(truth, EvaluationJsonContext.Default.TruthSet), cancellationToken);

	private static async Task<CommandResult> RunGitAsync(
		ICommandRunner runner,
		string directory,
		CancellationToken cancellationToken,
		params string[] arguments)
	{
		CommandResult result = await runner.RunAsync(["git", .. arguments], directory, cancellationToken).ConfigureAwait(false);
		return result.ExitCode == 0
			? result
			: throw new InvalidOperationException($"git {string.Join(' ', arguments)} exited with code {result.ExitCode}.");
	}

	private static async Task<string> GitAsync(
		ICommandRunner runner,
		string directory,
		CancellationToken cancellationToken,
		params string[] arguments)
	{
		CommandResult result = await RunGitAsync(runner, directory, cancellationToken, arguments).ConfigureAwait(false);
		return result.FirstLine ?? throw new InvalidOperationException($"git {string.Join(' ', arguments)} printed nothing.");
	}
}
