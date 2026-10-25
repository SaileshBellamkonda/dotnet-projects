// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// A scripted <see cref="ICliOutputParser"/> that records its arguments.
/// </summary>
internal sealed class FakeCliOutputParser(Func<string, string, string, string?, ParseOutcome> parse) : ICliOutputParser
{
	/// <summary>Gets the recorded calls: platform, command, raw output, and template name.</summary>
	public List<(string Platform, string Command, string Output, string? Template)> Calls { get; } = [];

	/// <summary>Gets the token of each call, in call order.</summary>
	public List<CancellationToken> Tokens { get; } = [];

	/// <inheritdoc/>
	public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		Calls.Add((platform, command, rawOutput, templateName));
		Tokens.Add(cancellationToken);
		return parse(platform, command, rawOutput, templateName);
	}
}
