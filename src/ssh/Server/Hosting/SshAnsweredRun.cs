// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

// A handler that goes on after it has answered, such as that of a channel or a subsystem: what follows the custom slot
// returns at the answer, and the caller then waits for the rest.
// Specification: none (GoldBull design).
internal sealed class SshAnsweredRun
{
	private readonly TaskCompletionSource _answered = new(TaskCreationOptions.RunContinuationsAsynchronously);

	/// <summary>Gets the run of the handler; completed when none was started.</summary>
	public Task Running { get; private set; } = Task.CompletedTask;

	/// <summary>Says that the handler has answered.</summary>
	public void Answer() => _ = _answered.TrySetResult();

	/// <summary>Starts the handler and returns once it has answered or ended.</summary>
	/// <returns><see langword="true"/>; a handler that fails before it answers throws.</returns>
	public async ValueTask<bool> StartAsync(Func<CancellationToken, ValueTask> handler, CancellationToken cancellationToken = default)
	{
		Running = handler(cancellationToken).AsTask();

		if (await Task.WhenAny(Running, _answered.Task).ConfigureAwait(false) == Running)
		{
			await Running.ConfigureAwait(false);
		}

		return true;
	}
}
