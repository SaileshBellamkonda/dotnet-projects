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

	/// <summary>
	/// Gets a value indicating whether the standard input of the child process is a file that holds the whole input.
	/// </summary>
	/// <value>The default is <see langword="false" />: the input is written into a pipe while the program runs.</value>
	/// <remarks>
	/// For a program that asks for the length of its input when it starts, as <c>wslc cp -</c> does. Output and error are
	/// then copied after the program has ended. Only Windows can do this, and such a command takes no
	/// <see cref="Environment" />.
	/// </remarks>
	public bool InputFromFile { get; init; }
}
