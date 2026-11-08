// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// What a <see cref="DeviceWorker"/> is asked to do and what it reports back to the test that hosts it.
/// </summary>
/// <param name="Target">The device the worker talks to.</param>
/// <param name="ThenStall">Whether the worker runs a command that never finishes after its first command.</param>
internal sealed record DeviceWorkerReport(DeviceTarget Target, bool ThenStall)
{
	/// <summary>Gets the outcome of the worker's first command.</summary>
	public TaskCompletionSource<CommandResult> Result { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets a source that completes when the worker's operation was cancelled by the host stopping.</summary>
	public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
}
