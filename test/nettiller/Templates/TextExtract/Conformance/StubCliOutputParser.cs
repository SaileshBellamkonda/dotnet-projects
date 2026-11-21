// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Templates.TextExtract.Conformance;

/// <summary>
/// A parser double for the tests of the fixture runner: it answers what a function says and records the platform, the command and the output of
/// its calls.
/// </summary>
/// <param name="respond">The answer to a call.</param>
internal sealed class StubCliOutputParser(Func<ParseOutcome> respond) : ICliOutputParser
{
	private readonly List<(string Platform, string Command, string RawOutput)> _calls = [];

	/// <summary>Gets the calls so far, in order.</summary>
	internal IReadOnlyList<(string Platform, string Command, string RawOutput)> Calls => _calls;

	/// <inheritdoc/>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		_calls.Add((platform, command, rawOutput));
		return respond();
	}
}
