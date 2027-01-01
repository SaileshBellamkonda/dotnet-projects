// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.AgentDotNet;

/// <summary>
/// The entry point of the agentdotnet command line tool.
/// </summary>
internal static class Program
{
	/// <summary>
	/// Reports that the tool has no commands yet.
	/// </summary>
	/// <returns>Always 1, so that a script does not take the run for a successful one.</returns>
	private static int Main()
	{
		Console.Error.WriteLine("agentdotnet has no commands yet.");
		return 1;
	}
}
