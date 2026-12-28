#nullable enable

using System;
using System.Collections.Generic;
using System.Diagnostics.Tracing;
using System.Linq;
using System.Threading;

using GoldBull.Berth.Runtimes.Wsl;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// The events of the commands that <see cref="CliRunner" /> runs, so that a run that hangs shows which command it waits
/// on, and whether the program or the end of its output is missing.
/// </summary>
/// <remarks>
/// <para>
/// A command has a <c>Starting</c> event, an <c>Exited</c> event when its program has ended and a <c>Completed</c> event
/// when the runner is done with it. <c>Exited</c> without <c>Completed</c> means that something still holds the output.
/// A command with its input from a file has no <c>Exited</c> event.
/// </para>
/// <para>
/// An event names the executable and the first three arguments only, such as <c>wslc exec id pg_isready</c>: later
/// arguments are those of the programs in the containers and may hold credentials. Of a command of <c>wsl.exe</c> with
/// <c>--exec</c> it names the first four words after that, which say what runs in the distribution.
/// </para>
/// </remarks>
[EventSource(Name = SourceName)]
internal sealed class CliEventSource : EventSource
{
	/// <summary>
	/// The name that a listener enables.
	/// </summary>
	public const string SourceName = "GoldBull-Berth-Cli";

	private const int NamedArguments = 3;

	private long _commands;

	private CliEventSource()
	{
	}

	/// <summary>
	/// Gets the one instance.
	/// </summary>
	/// <value>The source that every runner writes to.</value>
	public static CliEventSource Log { get; } = new();

	/// <summary>
	/// Writes the <c>Starting</c> event of a command.
	/// </summary>
	/// <param name="executable">The executable of the command.</param>
	/// <param name="arguments">The arguments of the command.</param>
	/// <returns>The number that the later events of this command carry.</returns>
	[NonEvent]
	public long Start(string executable, IEnumerable<string> arguments)
	{
		long command = Interlocked.Increment(ref _commands);

		if (IsEnabled())
		{
			Starting(command, CommandLine(executable, arguments));
		}

		return command;
	}

	private static string CommandLine(string executable, IEnumerable<string> arguments)
	{
		if (string.Equals(executable, WslCli.Executable, StringComparison.OrdinalIgnoreCase))
		{
			string[] program = [.. arguments.SkipWhile(static argument => argument != "--exec").Skip(1).Take(NamedArguments + 1)];
			if (program.Length > 0)
			{
				return string.Join(' ', program.Prepend(executable));
			}
		}

		return string.Join(' ', arguments.Take(NamedArguments).Prepend(executable));
	}

	/// <summary>
	/// The runner starts a program.
	/// </summary>
	/// <param name="command">The number of the command.</param>
	/// <param name="commandLine">The executable and the first arguments.</param>
	[Event(1, Level = EventLevel.Informational)]
	public void Starting(long command, string commandLine) => WriteEvent(1, command, commandLine);

	/// <summary>
	/// The program has ended; its output may not have.
	/// </summary>
	/// <param name="command">The number of the command.</param>
	/// <param name="exitCode">The exit code of the program.</param>
	[Event(2, Level = EventLevel.Informational)]
	public void Exited(long command, long exitCode) => WriteEvent(2, command, exitCode);

	/// <summary>
	/// The runner is done with the command, successfully or not.
	/// </summary>
	/// <param name="command">The number of the command.</param>
	[Event(3, Level = EventLevel.Informational)]
	public void Completed(long command) => WriteEvent(3, command);
}
