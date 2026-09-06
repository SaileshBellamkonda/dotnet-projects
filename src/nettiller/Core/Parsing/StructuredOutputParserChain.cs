// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Parsing;

/// <summary>
/// Asks the <see cref="IStructuredOutputParser"/>s in order of priority and returns the first document, falling through on a parser that does not cover the command or fails.
/// </summary>
/// <remarks>
/// <para>
/// The chain is the one place that turns "which parser parses this output" into an answer: a host registers parsers (<see cref="NetTillerStructuredParserBuilderExtensions.AddStructuredOutputParser{T}"/>, or the
/// package of a parser family), and a consumer of structured output (the state getters, a compliance check, the learn and diff feature) resolves the chain of its credential domain and calls
/// <see cref="TryParse"/>. The chain of a domain also holds the adapter of its <see cref="ICliOutputParser"/> (<see cref="NetTillerBuilderExtensions.UseOutputParser{T}"/>, or the template registration of
/// <c>UseTextExtractTemplates</c>) at <see cref="StructuredParserPriorities.CLI_ADAPTER"/>, so a host that only registered a CLI parser still gets documents. With no parser at all the chain answers
/// <see cref="StructuredParseStatus.NotFound"/>; it never needs a parser package.
/// </para>
/// <para>
/// The chain never throws for a parser failure. A parser that reports <see cref="StructuredParseStatus.Failed"/> or throws is skipped and the next one is asked; when no parser produced a document, the answer
/// is <see cref="StructuredParseStatus.Failed"/> if any parser failed (the reason of the first failure) and <see cref="StructuredParseStatus.NotFound"/> if none covered the command. The outcome carries a reason
/// and a fixed message, never text of the device or of the exception. A caller's cancellation is not a failure: it surfaces as <see cref="OperationCanceledException"/>.
/// </para>
/// <para>
/// The call is bounded by <see cref="StructuredParseLimits"/>: an output over the length limit is not passed to any parser, and the parsers share one time budget, measured with the
/// <see cref="TimeProvider"/> of the chain. The budget is cooperative; see <see cref="StructuredParseLimits"/>. The chain is immutable and safe for concurrent calls when its parsers are.
/// </para>
/// </remarks>
public sealed class StructuredOutputParserChain
{
	private readonly IStructuredOutputParser[] _parsers;
	private readonly StructuredParseLimits _limits;
	private readonly TimeProvider _time;

	/// <summary>Initializes a new instance of the <see cref="StructuredOutputParserChain"/> class.</summary>
	/// <param name="parsers">The parsers; they are ordered by <see cref="IStructuredOutputParser.Priority"/> once, here, and parsers of equal priority keep their order.</param>
	/// <param name="limits">The bounds of a call, or <see langword="null"/> for the defaults.</param>
	/// <param name="timeProvider">The clock of the time budget, or <see langword="null"/> for <see cref="TimeProvider.System"/>.</param>
	/// <exception cref="ArgumentNullException"><paramref name="parsers"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="parsers"/> holds <see langword="null"/>.</exception>
	public StructuredOutputParserChain(IEnumerable<IStructuredOutputParser> parsers, StructuredParseLimits? limits = null, TimeProvider? timeProvider = null)
	{
		ArgumentNullException.ThrowIfNull(parsers);

		List<(int Priority, IStructuredOutputParser Parser)> ordered = [];
		foreach (IStructuredOutputParser parser in parsers)
		{
			ArgumentNullException.ThrowIfNull(parser, nameof(parsers));
			ordered.Add((parser.Priority, parser));
		}

		_parsers = [.. ordered.OrderBy(static entry => entry.Priority).Select(static entry => entry.Parser)];
		_limits = limits ?? new StructuredParseLimits();
		_time = timeProvider ?? TimeProvider.System;
	}

	/// <summary>Gets the parsers in the order they are asked.</summary>
	/// <value>The parsers, lowest priority value first.</value>
	public IReadOnlyList<IStructuredOutputParser> Parsers => _parsers;

	/// <summary>Attempts to parse <paramref name="rawOutput"/> with the first parser that can.</summary>
	/// <param name="platform">The template platform name derived from the device type (<see cref="DeviceDriver.GetTemplatePlatform"/>).</param>
	/// <param name="command">The command whose output is parsed.</param>
	/// <param name="rawOutput">The sanitized output.</param>
	/// <param name="hostname">The device host name for hostname-scoped templates, or <see langword="null"/>.</param>
	/// <param name="templateName">An explicit template name, or <see langword="null"/> to look one up.</param>
	/// <param name="cancellationToken">A token to observe while parsing; it is also handed to the parsers.</param>
	/// <returns>The outcome; a document when a parser produced one, otherwise a reason (see the class remarks).</returns>
	/// <exception cref="ArgumentNullException"><paramref name="platform"/>, <paramref name="command"/> or <paramref name="rawOutput"/> is <see langword="null"/>.</exception>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was cancelled.</exception>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "A parser is third-party code; whatever it throws is a failure of that parser, reported as data without its message, and the next parser is asked.")]
	public StructuredParseOutcome TryParse(string platform, string command, string rawOutput, string? hostname = null, string? templateName = null, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(platform);
		ArgumentNullException.ThrowIfNull(command);
		ArgumentNullException.ThrowIfNull(rawOutput);
		cancellationToken.ThrowIfCancellationRequested();

		if (_parsers.Length == 0)
		{
			return StructuredParseOutcome.Without(StructuredParseStatus.NotFound, StructuredParseReason.NoParser);
		}

		if (rawOutput.Length > _limits.MaxInputLength)
		{
			return StructuredParseOutcome.Without(StructuredParseStatus.Failed, StructuredParseReason.InputTooLarge);
		}

		long start = _time.GetTimestamp();
		using CancellationTokenSource budget = _limits.Timeout == Timeout.InfiniteTimeSpan ? new CancellationTokenSource() : new CancellationTokenSource(_limits.Timeout, _time);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, budget.Token);
		StructuredParseReason failure = StructuredParseReason.None;

		foreach (IStructuredOutputParser parser in _parsers)
		{
			if (Expired(start, budget))
			{
				return StructuredParseOutcome.Without(StructuredParseStatus.Failed, StructuredParseReason.TimedOut);
			}

			StructuredParseOutcome? outcome;
			try
			{
				outcome = parser.TryParse(platform, command, rawOutput, hostname, templateName, linked.Token);
			}
			catch (OperationCanceledException)
			{
				cancellationToken.ThrowIfCancellationRequested();
				if (budget.IsCancellationRequested)
				{
					return StructuredParseOutcome.Without(StructuredParseStatus.Failed, StructuredParseReason.TimedOut);
				}

				failure = FirstFailure(failure, StructuredParseReason.ParserThrew);
				continue;
			}
			catch (Exception)
			{
				failure = FirstFailure(failure, StructuredParseReason.ParserThrew);
				continue;
			}

			// A parser that returns nothing, or a document-less "parsed", breaks the contract: it counts as a failure of that parser.
			switch (outcome?.Status)
			{
				case StructuredParseStatus.Parsed when outcome.Node is not null:
					return outcome;

				case StructuredParseStatus.NotFound:
					break;

				case null:
					failure = FirstFailure(failure, StructuredParseReason.ParserThrew);
					break;

				default:
					failure = FirstFailure(failure, StructuredParseReason.ParserFailed);
					break;
			}
		}

		return failure == StructuredParseReason.None
			? StructuredParseOutcome.Without(StructuredParseStatus.NotFound, StructuredParseReason.NoMatch)
			: StructuredParseOutcome.Without(StructuredParseStatus.Failed, failure);
	}

	private static StructuredParseReason FirstFailure(StructuredParseReason first, StructuredParseReason next) =>
		first == StructuredParseReason.None ? next : first;

	private bool Expired(long start, CancellationTokenSource budget) =>
		budget.IsCancellationRequested || (_limits.Timeout != Timeout.InfiniteTimeSpan && _time.GetElapsedTime(start) >= _limits.Timeout);
}
