// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.Json.Nodes;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// A parser double for the tests of the structured chain: it answers what a function says and records its calls.
/// </summary>
/// <param name="name">The name of the parser.</param>
/// <param name="priority">The priority of the parser.</param>
/// <param name="respond">The answer to a call; the call is recorded first.</param>
internal sealed class FakeStructuredParser(string name, int priority, Func<FakeStructuredParser.Call, StructuredParseOutcome> respond) : IStructuredOutputParser
{
	private readonly ConcurrentQueue<Call> _calls = new();

	/// <summary>One call of the parser.</summary>
	/// <param name="Platform">The platform.</param>
	/// <param name="Command">The command.</param>
	/// <param name="RawOutput">The output.</param>
	/// <param name="Hostname">The host name.</param>
	/// <param name="TemplateName">The template name.</param>
	/// <param name="CancellationToken">The token the chain handed over.</param>
	internal sealed record Call(string Platform, string Command, string RawOutput, string? Hostname, string? TemplateName, CancellationToken CancellationToken);

	/// <inheritdoc/>
	public string Name { get; } = name;

	/// <inheritdoc/>
	public int Priority { get; } = priority;

	/// <summary>Gets the calls so far, in order.</summary>
	internal IReadOnlyList<Call> Calls => [.. _calls];

	/// <summary>Creates a parser that parses every call into a document with one value.</summary>
	/// <param name="name">The name of the parser.</param>
	/// <param name="priority">The priority of the parser.</param>
	/// <returns>The parser.</returns>
	internal static FakeStructuredParser Parsing(string name, int priority) =>
		new(name, priority, call => StructuredParseOutcome.Parsed(new JsonObject { ["parser"] = name }));

	/// <summary>Creates a parser that covers nothing.</summary>
	/// <param name="name">The name of the parser.</param>
	/// <param name="priority">The priority of the parser.</param>
	/// <returns>The parser.</returns>
	internal static FakeStructuredParser Uncovering(string name, int priority) =>
		new(name, priority, static _ => StructuredParseOutcome.NotFound());

	/// <summary>Creates a parser that reports a failure.</summary>
	/// <param name="name">The name of the parser.</param>
	/// <param name="priority">The priority of the parser.</param>
	/// <returns>The parser.</returns>
	internal static FakeStructuredParser Failing(string name, int priority) =>
		new(name, priority, static _ => StructuredParseOutcome.Failed());

	/// <inheritdoc/>
	public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		Call call = new(platform, command, rawOutput, hostname, templateName, cancellationToken);
		_calls.Enqueue(call);
		return respond(call);
	}
}
