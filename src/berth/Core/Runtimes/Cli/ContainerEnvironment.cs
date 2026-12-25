#nullable enable

using System;
using System.Collections.Generic;
using System.Text;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Splits the environment of a container into the lines of an env file and the variables that are passed as <c>-e NAME</c>,
/// with their values in the environment of the command. Neither way puts a value into the arguments.
/// </summary>
internal sealed class ContainerEnvironment
{
	// The line reader of the env file gives up on a longer line.
	private const int MaxLineBytes = 64 * 1024 - 1;

	private ContainerEnvironment(IReadOnlyList<string> fileLines, IReadOnlyDictionary<string, string> passedVariables)
	{
		FileLines = fileLines;
		PassedVariables = passedVariables;
	}

	/// <summary>
	/// Gets the lines of the env file.
	/// </summary>
	/// <value>One <c>NAME=value</c> line per variable, taken literally by the command.</value>
	public IReadOnlyList<string> FileLines { get; }

	/// <summary>
	/// Gets the variables that an env file cannot carry.
	/// </summary>
	/// <value>The values by name. Each name is passed as <c>-e NAME</c>, the values go into <see cref="CliCommand.Environment" />.</value>
	public IReadOnlyDictionary<string, string> PassedVariables { get; }

	/// <summary>
	/// Splits variable assignments.
	/// </summary>
	/// <param name="runtimeName">The name of the runtime, for the failure message.</param>
	/// <param name="assignments">The assignments, each as <c>NAME=value</c>. The last one of a name wins.</param>
	/// <returns>The split environment.</returns>
	/// <exception cref="RuntimeSettingNotSupportedException">
	/// An assignment has no name or no value, or it can only be passed by name and that name configures the command itself.
	/// </exception>
	public static ContainerEnvironment Create(string runtimeName, IEnumerable<string> assignments)
	{
		OrderedDictionary<string, string> variables = new(StringComparer.Ordinal);

		foreach (string assignment in assignments)
		{
			int separator = assignment.IndexOf('=', StringComparison.Ordinal);

			// Without a value a command takes the variable of the host, which the caller did not ask for.
			if (separator < 1)
			{
				// The text of an assignment without a value may itself be a secret.
				throw Rejected(runtimeName, separator < 0 ? "(no value)" : "(empty name)");
			}

			variables[assignment[..separator]] = assignment[(separator + 1)..];
		}

		List<string> fileLines = [];
		OrderedDictionary<string, string> passedVariables = new(StringComparer.Ordinal);

		foreach ((string name, string value) in variables)
		{
			if (FitsIntoFile(name, value))
			{
				fileLines.Add($"{name}={value}");
			}
			else if (ConfiguresCommand(name))
			{
				throw Rejected(runtimeName, name);
			}
			else
			{
				passedVariables.Add(name, value);
			}
		}

		return new ContainerEnvironment(fileLines, passedVariables);
	}

	private static bool FitsIntoFile(string name, string value)
		=> name[0] != '#'
			&& name.AsSpan().IndexOfAny(" \t\r\n") < 0
			&& value.AsSpan().IndexOfAny('\r', '\n') < 0
			&& Encoding.UTF8.GetByteCount(name) + 1 + Encoding.UTF8.GetByteCount(value) <= MaxLineBytes;

	/// <summary>
	/// Returns a value indicating whether a variable of this name would change how a runtime command runs.
	/// </summary>
	/// <param name="name">The name of the variable.</param>
	/// <returns><see langword="true"/> for a name that must not be set for the command.</returns>
	internal static bool ConfiguresCommand(string name)
		=> name.Equals("PATH", StringComparison.OrdinalIgnoreCase)
			|| name.Equals("HOME", StringComparison.OrdinalIgnoreCase)
			|| name.Equals("USERPROFILE", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("DOCKER_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("CONTAINERD_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("NERDCTL_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("BUILDKIT_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("BUILDX_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("LD_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("DYLD_", StringComparison.OrdinalIgnoreCase)
			|| name.StartsWith("WSL", StringComparison.OrdinalIgnoreCase);

	private static RuntimeSettingNotSupportedException Rejected(string runtimeName, string name)
		=> new(runtimeName, new SettingRejection($"Env[{name}]", SupportedByAnotherRuntime: false));
}
