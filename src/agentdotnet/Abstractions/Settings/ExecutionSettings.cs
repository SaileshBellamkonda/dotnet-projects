// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.AgentDotNet.Settings;

/// <summary>
/// Represents how builds and tests are run.
/// </summary>
public sealed record ExecutionSettings
{
	/// <summary>Gets the command that every build and test runs through.</summary>
	/// <value>The program followed by its arguments, never a shell string; empty by default.</value>
	/// <exception cref="ArgumentException">Thrown when the program is blank or an argument is <see langword="null"/>.</exception>
	public IReadOnlyList<string> CommandPrefix
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			string[] copy = [.. value];
			if (copy.Length > 0 && (string.IsNullOrWhiteSpace(copy[0]) || copy.Contains(null)))
			{
				throw new ArgumentException("The program must not be blank and no argument may be null.", nameof(value));
			}

			field = copy;
		}
	} = [];

	/// <summary>Gets the parallelism cap of builds and tests.</summary>
	/// <value>The cap, at least 1, or <see langword="null"/> for no cap.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below 1.</exception>
	public int? MaxParallelism
	{
		get;
		init
		{
			if (value is int cap)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(cap, 1, nameof(value));
			}

			field = value;
		}
	}

	/// <summary>Gets how many test projects an affected test run starts side by side.</summary>
	/// <value>
	/// The limit, at least 1, or <see langword="null"/> for a quarter of the processors, at least 1 and at most 4.
	/// <see cref="MaxParallelism"/> also bounds it, and is shared among the projects that run together.
	/// </value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is below 1.</exception>
	public int? MaxParallelProjects
	{
		get;
		init
		{
			if (value is int limit)
			{
				ArgumentOutOfRangeException.ThrowIfLessThan(limit, 1, nameof(value));
			}

			field = value;
		}
	}

	/// <summary>Gets how long to wait while another command is working on the same work tree.</summary>
	/// <value>The wait, zero or more; 30 minutes by default. A command that waited this long does not run.</value>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when the value is negative.</exception>
	public TimeSpan LockWait
	{
		get;
		init
		{
			ArgumentOutOfRangeException.ThrowIfLessThan(value, TimeSpan.Zero, nameof(value));
			field = value;
		}
	} = TimeSpan.FromMinutes(30);

	/// <summary>Gets what is told that a command waits for another one.</summary>
	/// <value>The receiver of one line of text, or <see langword="null"/> to wait silently.</value>
	public Action<string>? Notice { get; init; }

	/// <summary>Gets the files that select no test when they change.</summary>
	/// <value>
	/// Globs relative to the workspace root. The default holds Markdown files, the <c>.github</c> and <c>.vscode</c>
	/// folders and the <c>.gitignore</c> and <c>.gitattributes</c> files.
	/// </value>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a glob is blank.</exception>
	public IReadOnlyList<string> IrrelevantFiles
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			string[] copy = [.. value];
			if (copy.Any(string.IsNullOrWhiteSpace))
			{
				throw new ArgumentException("A glob must not be blank.", nameof(value));
			}

			field = copy;
		}
	} = ["**/*.md", ".github/**", ".vscode/**", "**/.gitignore", "**/.gitattributes"];

	/// <summary>Gets the test traits that are left out of a test run.</summary>
	/// <value>Traits as <c>name=value</c>, such as <c>Category=Docker</c>. The default is empty.</value>
	/// <exception cref="ArgumentNullException">Thrown when the value is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">Thrown when a trait is not a <c>name=value</c> pair, or starts with <c>-</c>.</exception>
	public IReadOnlyList<string> ExcludedTraits
	{
		get;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			string[] copy = [.. value];
			if (copy.Any(static trait => !IsTrait(trait)))
			{
				throw new ArgumentException("A trait must be a 'name=value' pair that does not start with '-'.", nameof(value));
			}

			field = copy;
		}
	} = [];

	/// <summary>Gets the build configuration.</summary>
	/// <value>The configuration name; <c>Debug</c> by default.</value>
	/// <exception cref="ArgumentException">Thrown when the value is blank.</exception>
	public string Configuration
	{
		get;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			field = value;
		}
	} = "Debug";

	// A leading '-' would make the test command read the trait as an option.
	private static bool IsTrait(string? trait)
	{
		int separator = trait?.IndexOf('=', StringComparison.Ordinal) ?? -1;
		return separator > 0 && separator < trait!.Length - 1 && trait[0] != '-' && !string.IsNullOrWhiteSpace(trait[..separator]);
	}
}
