// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace GoldBull.Workflow.Steps.Script.Internal;

internal sealed partial class ScriptSteps
{
	/// <summary>The variable that carries the idempotency key.</summary>
	private const string IDEMPOTENCY_VARIABLE = "GB_IDEMPOTENCY_KEY";

	private static readonly TimeSpan _patternTimeout = TimeSpan.FromSeconds(1);

	/// <summary>Makes the expression that a whole argument has to match.</summary>
	/// <param name="pattern">The configured pattern.</param>
	/// <returns>The <see cref="Regex"/>, which gives up after a second.</returns>
	/// <exception cref="ArgumentException">Thrown when <paramref name="pattern"/> is not a regular expression.</exception>
	/// <remarks><c>\z</c> and not <c>$</c>, which also matches before a trailing newline.</remarks>
	internal static Regex Anchored(string pattern) => new($@"\A(?:{pattern})\z", RegexOptions.CultureInvariant, _patternTimeout);

	private static List<string> BuildArguments(string name, ScriptCommandOptions command, IReadOnlyList<string>? requested, CancellationToken cancellationToken)
	{
		// A copy, so that what is checked is what the program receives
		string[] added = requested is null ? [] : [.. requested];
		if (added.Length > 0 && !command.AllowArguments)
		{
			throw Refuse($"The command '{name}' takes no arguments.");
		}

		Regex? pattern = command.ArgumentPattern is { } text ? Anchored(text) : null;
		long started = Stopwatch.GetTimestamp();
		for (int index = 0; index < added.Length; index++)
		{
			cancellationToken.ThrowIfCancellationRequested();
			if (added[index] is not { } argument || argument.Contains('\0', StringComparison.Ordinal))
			{
				throw Refuse($"Argument {index} is null or holds a null character.");
			}

			if (pattern is null)
			{
				continue;
			}

			try
			{
				if (!pattern.IsMatch(argument))
				{
					throw Refuse($"Argument {index} is not allowed by the pattern of the command '{name}'.");
				}
			}
			catch (RegexMatchTimeoutException)
			{
				throw Refuse($"Argument {index} took too long to check against the pattern of the command '{name}'.");
			}

			// All arguments share this time, or many slow ones would add up
			if (Stopwatch.GetElapsedTime(started) > _patternTimeout)
			{
				throw Refuse($"The arguments took too long to check against the pattern of the command '{name}'.");
			}
		}

		return [.. command.FixedArguments, .. added];
	}

	private static bool IsBelow(string path, string root)
	{
		string relative = Path.GetRelativePath(root, path);
		return !Path.IsPathRooted(relative)
			&& relative != ".."
			&& !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
	}

	// With the root of the drive as the only root, the resolver follows every link of the path.
	private static string FollowLinks(string path)
		=> new ConfinedPathResolver([Path.GetPathRoot(path)!]).Resolve(path, ConfinedPathIntent.Read);

	private (string Name, ScriptCommandOptions Command) FindCommand(string? name)
		=> name is not null && options.Commands.TryGetValue(name, out ScriptCommandOptions? command)
			? (name, command)
			: throw Refuse("The command is not configured.");

	private TimeSpan CheckTimeout(TimeSpan? requested)
	{
		if (requested is not { } timeout)
		{
			return options.DefaultTimeout;
		}

		return timeout > TimeSpan.Zero && timeout <= options.MaxTimeout
			? timeout
			: throw Refuse($"Timeout must be greater than zero and at most {options.MaxTimeout}.");
	}

	private Dictionary<string, string> BuildEnvironment(string name, ScriptCommandOptions command, ScriptRunRequestV1 request)
	{
		// Windows takes names that differ in case for one variable
		StringComparer names = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
		Dictionary<string, string> environment = new(names);
		foreach (string inherited in options.InheritedEnvironment)
		{
			if (Environment.GetEnvironmentVariable(inherited) is { } value)
			{
				environment[inherited] = value;
			}
		}

		// Only the key of the request sets this variable, so that a program can trust it
		_ = environment.Remove(IDEMPOTENCY_VARIABLE);

		foreach ((string variable, string value) in request.Environment ?? ReadOnlyDictionary<string, string>.Empty)
		{
			if (names.Equals(variable, IDEMPOTENCY_VARIABLE) || !command.AllowedEnvironment.Contains(variable, StringComparer.Ordinal))
			{
				throw Refuse($"A variable of the request is not allowed by the command '{name}'.");
			}

			if (value is null || value.Contains('\0', StringComparison.Ordinal))
			{
				throw Refuse("A variable of the request has no value or holds a null character.");
			}

			environment[variable] = value;
		}

		if (request.IdempotencyKey is { } key)
		{
			environment[IDEMPOTENCY_VARIABLE] = string.IsNullOrWhiteSpace(key) || key.Any(char.IsControl)
				? throw Refuse("IdempotencyKey must not be blank or hold a control character.")
				: key;
		}

		return environment;
	}

	/// <summary>Checks where the program is and where it runs.</summary>
	/// <returns>The working folder of the program.</returns>
	private string CheckFolders(string name, ScriptCommandOptions command, string? requested)
	{
		string program = Path.GetFullPath(command.FileName);
		ThrowIfInWorkingRoot(program, $"The program of the command '{name}'");

		// A script that an interpreter gets this way runs like a program
		foreach (string argument in command.FixedArguments.Where(static argument => Path.IsPathFullyQualified(argument)))
		{
			ThrowIfInWorkingRoot(Path.GetFullPath(argument), $"A file that a fixed argument of the command '{name}' names");
		}

		// Not the current folder of the worker, which a workflow may be able to write to. Who can write to the folder of the
		// program can replace the program already.
		if (requested is null)
		{
			return Path.GetDirectoryName(program)!;
		}

		if (string.IsNullOrWhiteSpace(requested) || requested.Contains('\0', StringComparison.Ordinal))
		{
			throw Refuse("The working folder is empty or holds a null character.");
		}

		string folder;
		try
		{
			folder = new ConfinedPathResolver(options.AllowedWorkingRoots).Resolve(requested, ConfinedPathIntent.Read);
		}
		catch (ConfinedPathException exception)
		{
			throw Refuse($"The working folder is refused ({exception.Reason}).");
		}

		return Directory.Exists(folder) ? folder : throw Refuse("The working folder does not exist or is no folder.");
	}

	// Programs write below the working roots, so a file there could be replaced. Both the names and where their links lead
	// are compared.
	private void ThrowIfInWorkingRoot(string file, string subject)
	{
		if (options.AllowedWorkingRoots.Count == 0)
		{
			return;
		}

		try
		{
			string[] names = [file, FollowLinks(file)];
			foreach (string configured in options.AllowedWorkingRoots)
			{
				string root = Path.GetFullPath(configured);
				string target = FollowLinks(root);
				if (names.Any(path => IsBelow(path, root) || IsBelow(path, target)))
				{
					throw Refuse($"{subject} lies below a working root.");
				}
			}
		}
		catch (ConfinedPathException exception)
		{
			throw Refuse($"{subject} cannot be checked ({exception.Reason}).");
		}
	}
}
