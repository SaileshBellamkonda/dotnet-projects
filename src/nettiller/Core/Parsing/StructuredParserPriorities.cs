// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// The conventional <see cref="IStructuredOutputParser.Priority"/> values: a lower value is asked first.
/// </summary>
/// <remarks>
/// <para>
/// A parser that knows one command exactly is asked before a parser that fits many commands to a template, and the adapter of the <see cref="ICliOutputParser"/> of a host is asked after every conventional parser (a
/// parser that is given a value above <see cref="CLI_ADAPTER"/> is asked after it), because it is the continuity path and its records are flat. The values leave room between them for a parser to sit in between.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
public static class StructuredParserPriorities
{
	/// <summary>The priority of a parser that is written for one command (nested documents with fixed keys).</summary>
	public const int COMMAND_PARSER = 100;

	/// <summary>The priority of a parser that fits any command to a template (flat records from a template catalogue).</summary>
	public const int TEMPLATE = 200;

	/// <summary>The priority of the adapter of the <see cref="ICliOutputParser"/> of the host, which the chain adds itself.</summary>
	public const int CLI_ADAPTER = 1000;
}
