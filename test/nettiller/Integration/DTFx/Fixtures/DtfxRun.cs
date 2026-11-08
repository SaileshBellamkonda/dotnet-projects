// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// A finished orchestration: its final state, its deserialized result, and the history of its execution as the server returned it.
/// </summary>
/// <typeparam name="TResult">The result type of the orchestration.</typeparam>
/// <param name="State">The final state.</param>
/// <param name="Result">The result, or <see langword="default"/> when the orchestration did not complete.</param>
/// <param name="HistoryJson">The history of the execution as JSON.</param>
/// <param name="WorkerLog">The lines the worker and the server logged about the instance, oldest first, each with its time (a line may carry an exception that runs over several lines); <see langword="null"/> when the run was built without them.</param>
internal sealed record DtfxRun<TResult>(OrchestrationState State, TResult? Result, string HistoryJson, IReadOnlyList<string>? WorkerLog = null)
{
	private const int MAX_LOG_LINE_LENGTH = 300;

	/// <summary>Gets the instance id.</summary>
	public string InstanceId => State.OrchestrationInstance.InstanceId;

	/// <summary>Gets the parsed history.</summary>
	public DtfxHistory History => DtfxHistory.Parse(HistoryJson);

	/// <summary>Gets the result, failing the test with the orchestration's failure output and the account of the run (see <see cref="Describe"/>) when it did not complete with one.</summary>
	public TResult Completed => State.OrchestrationStatus == OrchestrationStatus.Completed && Result is not null
		? Result
		: throw new Xunit.Sdk.XunitException($"Orchestration {InstanceId} ended {State.OrchestrationStatus}, not Completed. Output: {State.Output}{Environment.NewLine}{Describe()}");

	/// <summary>
	/// Describes the run for a failure message: the history of the execution event by event, with the time of each, and what the worker and the server logged about the instance. A failed run
	/// then explains itself (an event that is missing, a duplicate, a gap as long as a lock timeout) without a second run.
	/// </summary>
	/// <returns>The history timeline, then the log lines of the instance.</returns>
	public string Describe()
	{
		string log = WorkerLog is { Count: > 0 } lines ? string.Join(Environment.NewLine, lines.Select(static line => Shorten(line))) : "(none)";
		return $"History of {InstanceId} ({State.CreatedTime:HH:mm:ss.fff} to {State.CompletedTime:HH:mm:ss.fff} UTC):{Environment.NewLine}{History.Timeline()}Worker and server log about the instance:{Environment.NewLine}{log}";
	}

	/// <summary>
	/// Checks a condition about the run and, when it does not hold, fails with the message and the account of the run (see <see cref="Describe"/>), so a count or a value that came out wrong
	/// shows what the orchestration did and when, and what the process was doing meanwhile.
	/// </summary>
	/// <param name="condition">The condition.</param>
	/// <param name="message">What was expected, with the values that were found.</param>
	/// <exception cref="Xunit.Sdk.XunitException"><paramref name="condition"/> is <see langword="false"/>.</exception>
	public void Expect(bool condition, string message)
	{
		if (!condition)
		{
			throw new Xunit.Sdk.XunitException($"{message}{Environment.NewLine}{Describe()}");
		}
	}

	// A log entry with an exception runs over many lines; the first line says what happened, and the time of it is what the account is for.
	private static string Shorten(string line)
	{
		int end = line.IndexOfAny(['\r', '\n']);
		string first = end < 0 ? line : line[..end];
		return first.Length > MAX_LOG_LINE_LENGTH ? string.Concat(first.AsSpan(0, MAX_LOG_LINE_LENGTH), "...") : first;
	}
}
