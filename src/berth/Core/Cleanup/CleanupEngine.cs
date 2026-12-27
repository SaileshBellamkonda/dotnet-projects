#nullable enable

using System.Collections.Generic;

namespace GoldBull.Berth.Cleanup;

/// <summary>
/// The command of an engine, as a process outside of the library starts it.
/// </summary>
/// <param name="FileName">The program.</param>
/// <param name="Arguments">The arguments that precede those of an engine command.</param>
/// <param name="ContainerListVerb">The command that lists containers.</param>
internal sealed record CleanupEngine(string FileName, IReadOnlyList<string> Arguments, string ContainerListVerb = "ps")
{
	/// <summary>
	/// Gets the variables the program needs to reach the engine.
	/// </summary>
	/// <value>The variables, by name.</value>
	public IReadOnlyDictionary<string, string> Environment { get; init; } = new Dictionary<string, string>();
}
