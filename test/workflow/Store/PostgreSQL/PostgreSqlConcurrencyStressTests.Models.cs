// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging.Abstractions;

namespace GoldBull.Workflow.Store;

public sealed partial class PostgreSqlConcurrencyStressTests
{
	#region Measurement

	/// <summary>How a failed call of the fan-in measurement is counted.</summary>
	private enum FanInFailure
	{
		/// <summary>A deadlock, SQLSTATE <c>40P01</c>.</summary>
		Deadlock,

		/// <summary>A late-key abort: the call met a late key in each of its five attempts.</summary>
		LateKey,

		/// <summary>Anything else.</summary>
		Other,
	}

	/// <summary>What one variant of the fan-in measurement does.</summary>
	/// <param name="Label">The text each line of the variant begins with.</param>
	/// <param name="CallsPerCaller">How many calls each caller makes in a repeat.</param>
	/// <param name="CheckpointEvery">Every how many calls a caller makes a checkpoint and not a send: 1 for every call, 0 for none.</param>
	/// <param name="Description">How the line says what the calls are.</param>
	/// <param name="ReportsKinds">Whether the variant also prints its statistics by kind of call.</param>
	private sealed record FanInPlan(string Label, int CallsPerCaller, int CheckpointEvery, string Description, bool ReportsKinds)
	{
		/// <summary>Gets how many checkpoints each caller makes in a repeat, which is how many claims it needs.</summary>
		public int CheckpointsPerCaller => CheckpointEvery == 0 ? 0 : CallsPerCaller / CheckpointEvery;

		/// <summary>Tells whether the call of that number, counted from zero, is a checkpoint.</summary>
		/// <param name="call">The number of the call.</param>
		/// <returns><see langword="true"/> for a checkpoint; <see langword="false"/> for a send.</returns>
		public bool IsCheckpoint(int call) => CheckpointEvery > 0 && call % CheckpointEvery == CheckpointEvery - 1;
	}

	/// <summary>How the calls of one caller of the fan-in measurement fared.</summary>
	/// <param name="Latencies">The latency of every call in milliseconds, a failed call's included.</param>
	/// <param name="SendLatencies">The latencies of the sends among them.</param>
	/// <param name="CheckpointLatencies">The latencies of the checkpoints among them.</param>
	/// <param name="Deadlocks">How many calls ended in a deadlock.</param>
	/// <param name="LateKeys">How many calls ended in a late-key abort.</param>
	/// <param name="Failures">How many calls ended in any other failure.</param>
	private sealed record FanInCaller(List<double> Latencies, List<double> SendLatencies, List<double> CheckpointLatencies, int Deadlocks, int LateKeys, int Failures);

	/// <summary>The latency statistics of one kind of call in one repeat, in milliseconds.</summary>
	/// <param name="Calls">How many calls of the kind the repeat made.</param>
	/// <param name="P50">The 50th percentile of their latencies.</param>
	/// <param name="P95">The 95th percentile of their latencies.</param>
	/// <param name="Max">The longest of them.</param>
	private sealed record KindStats(int Calls, double P50, double P95, double Max);

	/// <summary>The statistics of one repeat of the fan-in measurement, in milliseconds.</summary>
	/// <param name="Calls">How many calls the repeat made.</param>
	/// <param name="P50">The 50th percentile of the calls' latencies.</param>
	/// <param name="P95">The 95th percentile of the calls' latencies.</param>
	/// <param name="Max">The longest call.</param>
	/// <param name="Total">How long all the calls took, from the gate to the last.</param>
	/// <param name="Deadlocks">How many calls ended in a deadlock.</param>
	/// <param name="LateKeys">How many calls ended in a late-key abort.</param>
	/// <param name="Failures">How many calls ended in any other failure.</param>
	/// <param name="Sends">The statistics of the sends among the calls.</param>
	/// <param name="Checkpoints">The statistics of the checkpoints among the calls.</param>
	private sealed record FanInRepeat(int Calls, double P50, double P95, double Max, double Total, int Deadlocks, int LateKeys, int Failures, KindStats Sends, KindStats Checkpoints);

	/// <summary>A finished instance and the claimed step it left outstanding.</summary>
	/// <param name="InstanceId">The instance id.</param>
	/// <param name="Step">The claim on its step, held with a lease that outlasts the run.</param>
	private sealed record TerminalSlot(string InstanceId, StepClaim Step);

	/// <summary>A running instance claimed in setup, whose checkpoint a round makes.</summary>
	/// <param name="InstanceId">The instance id.</param>
	/// <param name="Claim">The claim, held with a lease that outlasts the run.</param>
	private sealed record ParentSlot(string InstanceId, WorkflowClaim Claim);

	/// <summary>What one round works on: the prepared instances and the ids that have no instance when it starts.</summary>
	/// <param name="Number">The round's number, from zero.</param>
	/// <param name="Terminals">The finished instances with an outstanding step.</param>
	/// <param name="BootstrapParents">The claimed instances whose checkpoints start the children and the entities.</param>
	/// <param name="MutualParents">The claimed instances whose checkpoints message each other.</param>
	/// <param name="EventParent">The claimed instance whose checkpoint messages existing and missing ids, if the plan has one.</param>
	/// <param name="FreshIds">Ids that no instance has, created by the plan's creates and sent to by its sends.</param>
	/// <param name="ChildIds">Ids that no instance has, started as sub-workflows by bootstraps.</param>
	/// <param name="EntityIds">Entity-shaped ids that no instance has, signalled with a bootstrap.</param>
	private sealed record RoundPlan(
		int Number,
		IReadOnlyList<TerminalSlot> Terminals,
		IReadOnlyList<ParentSlot> BootstrapParents,
		IReadOnlyList<ParentSlot> MutualParents,
		ParentSlot? EventParent,
		IReadOnlyList<string> FreshIds,
		IReadOnlyList<string> ChildIds,
		IReadOnlyList<string> EntityIds)
	{
		/// <summary>Gets every id the batched sends address: finished and running instances, and the ids that are missing.</summary>
		public IReadOnlyList<string> SendTargets =>
		[
			.. Terminals.Select(terminal => terminal.InstanceId),
			.. BootstrapParents.Select(parent => parent.InstanceId),
			.. MutualParents.Select(parent => parent.InstanceId),
			.. EventParent is null ? [] : new[] { EventParent.InstanceId },
			.. FreshIds,
			.. ChildIds,
			.. EntityIds,
		];
	}

	/// <summary>When a call ran, on the monotonic clock.</summary>
	/// <param name="Shape">The shape the call belongs to.</param>
	/// <param name="Round">The round it ran in.</param>
	/// <param name="Key">What identifies it within its round and shape.</param>
	/// <param name="Start">The timestamp at which it began.</param>
	/// <param name="End">The timestamp at which it ended.</param>
	private sealed record CallInterval(Shape Shape, int Round, string Key, long Start, long End);

	/// <summary>What a run found, with the text that prints it.</summary>
	/// <param name="Failures">What makes the run fail, empty for a clean run: a deadlock, an unexpected exception, a timeout, or a plan that did not run.</param>
	/// <param name="Text">The full report: the verdict, the counts per shape, and the details of the first deadlock and the first unexpected exceptions.</param>
	private sealed record StressReport(IReadOnlyList<string> Failures, string Text);

	#endregion
}
