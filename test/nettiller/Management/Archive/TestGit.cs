// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Text;

namespace GoldBull.NetTiller.Management.Archive;

/// <summary>
/// The <c>git</c> that the tests read a repository with. Every call names its repository, runs inside the temporary directory of the test and reads no
/// configuration of the user or the system.
/// </summary>
internal static class TestGit
{
	private static readonly Version _minimum = new(2, 28);

	private static readonly Lazy<string?> _problem = new(Probe);

	/// <summary>Fails the test when there is no <c>git</c> of the needed version: a test of the Git store must not pass without one.</summary>
	public static void Require()
	{
		if (_problem.Value is { } problem)
		{
			Assert.Fail(problem);
		}
	}

	/// <summary>Runs <c>git</c> and fails the test when it fails.</summary>
	/// <param name="sandbox">The temporary directory of the test, which is the working directory.</param>
	/// <param name="repository">The repository, inside <paramref name="sandbox"/>.</param>
	/// <param name="arguments">The arguments after <c>--git-dir</c>.</param>
	/// <returns>What <c>git</c> wrote to its standard output.</returns>
	public static async Task<byte[]> RunAsync(string sandbox, string repository, params string[] arguments)
	{
		ProcessStartInfo start = new("git")
		{
			UseShellExecute = false,
			RedirectStandardOutput = true,
			RedirectStandardError = true,
			WorkingDirectory = sandbox,
		};
		start.ArgumentList.Add("--git-dir=" + repository);
		foreach (string argument in arguments)
		{
			start.ArgumentList.Add(argument);
		}

		Isolate(start, sandbox);

		using Process process = Process.Start(start)!;
		using MemoryStream output = new();
		Task<string> error = process.StandardError.ReadToEndAsync(TestContext.Current.CancellationToken);
		await process.StandardOutput.BaseStream.CopyToAsync(output, TestContext.Current.CancellationToken);
		await process.WaitForExitAsync(TestContext.Current.CancellationToken);

		Assert.True(process.ExitCode == 0, $"git {string.Join(' ', arguments)} ended with {process.ExitCode.ToString(CultureInfo.InvariantCulture)}: {await error}");
		return output.ToArray();
	}

	/// <summary>Runs <c>git</c> and gives its output as text without the last line end.</summary>
	/// <param name="sandbox">The temporary directory of the test.</param>
	/// <param name="repository">The repository, inside <paramref name="sandbox"/>.</param>
	/// <param name="arguments">The arguments after <c>--git-dir</c>.</param>
	/// <returns>The output.</returns>
	public static async Task<string> TextAsync(string sandbox, string repository, params string[] arguments) =>
		Encoding.UTF8.GetString(await RunAsync(sandbox, repository, arguments)).TrimEnd('\n', '\r');

	private static void Isolate(ProcessStartInfo start, string sandbox)
	{
		foreach (string name in start.Environment.Keys.Where(static name => name.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
		{
			_ = start.Environment.Remove(name);
		}

		string home = Path.Combine(sandbox, GitStoreSandbox.TEST_HOME);
		_ = Directory.CreateDirectory(home);
		start.Environment["HOME"] = home;
		start.Environment["XDG_CONFIG_HOME"] = home;
		start.Environment["USERPROFILE"] = home;
		start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
		start.Environment["GIT_CONFIG_GLOBAL"] = Path.Combine(home, "no-such-config");
		start.Environment["GIT_TERMINAL_PROMPT"] = "0";
	}

	private static string? Probe()
	{
		const string NEEDED = "The tests of the Git store need git 2.28 or later on the PATH.";
		ProcessStartInfo start = new("git") { UseShellExecute = false, RedirectStandardOutput = true };
		start.ArgumentList.Add("--version");
		try
		{
			using Process process = Process.Start(start)!;
			string[] words = process.StandardOutput.ReadToEnd().Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
			process.WaitForExit();

			// "git version 2.53.0", on Windows with ".windows.1" behind it.
			string[] parts = words.Length > 2 ? words[2].Split('.') : [];
			return parts.Length > 1 && Version.TryParse(parts[0] + "." + parts[1], out Version? version) && version >= _minimum ? null : NEEDED;
		}
		catch (System.ComponentModel.Win32Exception)
		{
			return NEEDED;
		}
	}
}
