// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

using GoldBull.AgentDotNet.Execution.Testing;

namespace GoldBull.AgentDotNet.Execution.Verify;

/// <summary>
/// Reads a failed test as a failed CsCheck property and builds the commands that replay it.
/// </summary>
/// <remarks>
/// The message and the names come from tests, and the commands are run by a shell. Only a seed and a test name made of
/// known characters, and a project path that can be quoted, are put into a command.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Constants of this repository are upper case.")]
public static partial class CsCheckFailureReader
{
	private const int TIMEOUT_MILLISECONDS = 1000;

	private const string REPLAY_NOTE =
		"A replay is judged by whether the test fails, not by an equal seed. A SampleParallel failure may not reproduce.";

	/// <summary>
	/// Reads a failed test.
	/// </summary>
	/// <param name="failure">The failed test.</param>
	/// <param name="project">The path of the test project.</param>
	/// <returns>The property failure, or <see langword="null"/> when the failure is not one of CsCheck.</returns>
	/// <exception cref="ArgumentNullException">Thrown when <paramref name="failure"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when <paramref name="project"/> is blank.</exception>
	public static CsCheckFailure? Read(TestFailure failure, string project)
	{
		ArgumentNullException.ThrowIfNull(failure);
		ArgumentException.ThrowIfNullOrWhiteSpace(project);

		bool announced = failure.Message.Contains("Set seed: \"", StringComparison.Ordinal);
		if (!announced && !failure.Message.StartsWith("CsCheck.CsCheckException", StringComparison.Ordinal))
		{
			return null;
		}

		string test = failure.Method ?? failure.Name;

		// The first one is CsCheck's own: the counterexample, which a test controls, follows it.
		Match match = SetSeed().Match(failure.Message);
		string? seed = match.Success && SeedText().IsMatch(match.Groups["seed"].Value) ? match.Groups["seed"].Value : null;
		if (seed is null)
		{
			return new CsCheckFailure(test, null, null, "Replay is unavailable: the failure message has no readable seed.");
		}

		if (failure.Method is not string method || !MethodName().IsMatch(method))
		{
			return new CsCheckFailure(test, seed, null, "Replay is unavailable: the report gives no test method that can be put into a command.");
		}

		if (Quote(project) is not string path)
		{
			return new CsCheckFailure(test, seed, null, "Replay is unavailable: the project path cannot be put into a command.");
		}

		// A seed can start with '-', which would read as an option of its own.
		string option = seed.StartsWith('-') ? "--seed=" : "--seed ";
		ReplayCommand replay = new(
			$"agentdotnet verify --project {path} --test {method} {option}{seed}",
			$"dotnet test --project {path} -e CsCheck_Seed={seed} --filter-method {method}");
		return new CsCheckFailure(test, seed, replay, REPLAY_NOTE);
	}

	// Bare or in double quotes, so that the command reads the same to a POSIX shell, cmd and PowerShell.
	private static string? Quote(string path)
	{
		if (PlainPath().IsMatch(path))
		{
			return path;
		}

		return QuotablePath().IsMatch(path) ? "\"" + path + "\"" : null;
	}

	[GeneratedRegex(@"Set seed: ""(?<seed>[^""]*)""", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TIMEOUT_MILLISECONDS)]
	private static partial Regex SetSeed();

	// The characters of a CsCheck seed.
	[GeneratedRegex(@"^[0-9A-Za-z_-]{1,32}\z", RegexOptions.CultureInvariant, TIMEOUT_MILLISECONDS)]
	private static partial Regex SeedText();

	[GeneratedRegex(@"^\w+([.+]\w+)*\z", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TIMEOUT_MILLISECONDS)]
	private static partial Regex MethodName();

	[GeneratedRegex(@"^[\w./\\:][\w./\\:+-]*\z", RegexOptions.CultureInvariant, TIMEOUT_MILLISECONDS)]
	private static partial Regex PlainPath();

	// Without the characters that a shell still reads inside double quotes.
	[GeneratedRegex(@"^[\w ./\\:+\-()\[\]{}&',;=@#~]+\z", RegexOptions.CultureInvariant, TIMEOUT_MILLISECONDS)]
	private static partial Regex QuotablePath();
}
