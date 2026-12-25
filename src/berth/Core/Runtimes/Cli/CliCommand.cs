#nullable enable

using System.Collections.Generic;
using System.IO;

namespace GoldBull.Berth.Runtimes.Cli;

/// <summary>
/// Describes one start of a command. No shell takes part, so no argument is ever parsed again.
/// </summary>
/// <param name="FileName">The executable, as a path or a name that is searched for.</param>
/// <param name="Arguments">The arguments, one element each. They are visible to other processes, so they never hold a secret.</param>
internal sealed record CliCommand(string FileName, IReadOnlyList<string> Arguments)
{
	/// <summary>
	/// Gets the variables that are added to the environment of the child process.
	/// </summary>
	/// <value>The variables by name. The default is <see langword="null" />.</value>
	/// <remarks>A launcher that runs the command somewhere else, such as in a WSL distribution, forwards these variables.</remarks>
	public IReadOnlyDictionary<string, string>? Environment { get; init; }

	/// <summary>
	/// Gets the data that is written to the standard input of the child process.
	/// </summary>
	/// <value>The data, read from the current position. The default is <see langword="null" />, which closes the input at once.</value>
	public Stream? StandardInput { get; init; }
}
