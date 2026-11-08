// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Integration.AotSmoke.Steps;

/// <summary>
/// The structured parser chain: a parser registered through the builder is part of the chain of its domain, the chain asks the parsers in order of priority, and the document comes back
/// as a JSON node that serialises the same way in every build mode.
/// </summary>
internal static class ParserStep
{
	/// <summary>Runs the step.</summary>
	/// <param name="host">The application.</param>
	/// <param name="cancellationToken">The token that ends the run.</param>
	/// <returns>A task that completes when the step is done.</returns>
	internal static Task RunAsync(SmokeHost host, CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(host);

		SmokeOutput.Section("parsers");
		StructuredOutputParserChain chain = host.Provider.GetRequiredService<StructuredOutputParserChain>();
		SmokeOutput.Fact("parsers", string.Join(',', chain.Parsers.Select(static parser => parser.Name + ":" + SmokeOutput.Number(parser.Priority))));

		StructuredParseOutcome parsed = chain.TryParse("cisco_ios", "show version", ScriptedTelnetDevice.VERSION_TEXT, "lab-r1", cancellationToken: cancellationToken);
		SmokeOutput.Fact("show version", parsed.Status + " " + (parsed.Node?.ToJsonString() ?? "(none)"));
		SmokeOutput.Check("the registered parser parsed the version", parsed.Status == StructuredParseStatus.Parsed && string.Equals(parsed.Node?["version"]?.GetValue<string>(), "15.9(3)M", StringComparison.Ordinal));

		StructuredParseOutcome other = chain.TryParse("cisco_ios", "show clock", "10:11:12.000 UTC Mon Jan 1 2024", cancellationToken: cancellationToken);
		SmokeOutput.Fact("show clock", other.Status + " " + (other.Node?.ToJsonString() ?? "(none)"));

		StructuredOutputParserChain small = new(chain.Parsers, new StructuredParseLimits { MaxInputLength = 64 });
		StructuredParseOutcome large = small.TryParse("cisco_ios", "show version", ScriptedTelnetDevice.VERSION_TEXT, cancellationToken: cancellationToken);
		SmokeOutput.Fact("oversized output", large.Status + " " + large.Reason);
		SmokeOutput.Check("oversized output is refused", large.Status == StructuredParseStatus.Failed && large.Reason == StructuredParseReason.InputTooLarge);

		StructuredOutputParserChain lab = host.Provider.GetRequiredKeyedService<StructuredOutputParserChain>(SmokeHost.LAB_KEY);
		SmokeOutput.Fact("lab parsers", string.Join(',', lab.Parsers.Select(static parser => parser.Name)));
		return Task.CompletedTask;
	}
}
