// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Adapters;
using GoldBull.NetTiller.TestKit.Contracts;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Runs the structured output parser contract against the adapter of a CLI parser.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit discovers only public test classes; this class inherits its tests from the adapter base.")]
public sealed class CliOutputParserAdapterContractTests : StructuredOutputParserContractTests
{
	/// <inheritdoc/>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The adapter base owns the harness and disposes it after the scenario.")]
	protected override ValueTask<IStructuredOutputParserContractHarness> CreateHarnessAsync() =>
		ValueTask.FromResult<IStructuredOutputParserContractHarness>(new Harness());

	private sealed class Harness : IStructuredOutputParserContractHarness
	{
		private readonly CliOutputParserAdapter _parser = new(new CoveringCliParser(), AllDrivers.Registry);

		public IStructuredOutputParser Parser => _parser;

		// The adapter is the parser that holds the CLI_ADAPTER priority on purpose.
		public bool RanksWithTheCliAdapter { get; } = true;

		public StructuredParserContractSample Covered { get; } = new("cisco_ios", "show version", "version 15.2");

		public StructuredParserContractSample Uncovered { get; } = new("cisco_ios", "show nothing", "nothing here");

		public ValueTask DisposeAsync() => ValueTask.CompletedTask;
	}

	/// <summary>A CLI parser that knows one command: it turns "version X" into one record and finds no template for anything else.</summary>
	private sealed class CoveringCliParser : ICliOutputParser
	{
		public ParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(platform);
			ArgumentNullException.ThrowIfNull(command);
			ArgumentNullException.ThrowIfNull(rawOutput);

			if (command != "show version")
			{
				return new ParseOutcome(ParseStatus.TemplateNotFound, []);
			}

			return rawOutput.StartsWith("version ", StringComparison.Ordinal)
				? new ParseOutcome(ParseStatus.Parsed, [new ParsedRecord(new Dictionary<string, string> { ["version"] = rawOutput[8..] }, new Dictionary<string, IReadOnlyList<string>>())])
				: new ParseOutcome(ParseStatus.Failed, []);
		}
	}
}
