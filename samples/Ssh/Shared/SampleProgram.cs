// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Server.Handlers;

namespace GoldBull.Ssh.Samples;

/// <summary>
/// A program of a session that is a method of this process and exits with 0 when the method returns.
/// </summary>
internal sealed class SampleProgram : ISshSessionProgram
{
	private readonly CancellationTokenSource _stop = new();

	/// <summary>Initializes a new instance of the <see cref="SampleProgram"/> class and starts it.</summary>
	/// <param name="run">What the program does; its token is cancelled when the channel goes.</param>
	public SampleProgram(Func<CancellationToken, Task> run) => Completion = RunAsync(run, _stop.Token);

	/// <inheritdoc/>
	public Task<SshSessionExit> Completion { get; }

	/// <inheritdoc/>
	public ValueTask ResizeAsync(SshTerminalSize size, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public ValueTask SignalAsync(string signalName, CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

	/// <inheritdoc/>
	public ValueTask<bool> BreakAsync(TimeSpan length, CancellationToken cancellationToken = default) => ValueTask.FromResult(false);

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync().ConfigureAwait(false);
		await ((Task)Completion).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_stop.Dispose();
	}

	private static async Task<SshSessionExit> RunAsync(Func<CancellationToken, Task> run, CancellationToken cancellationToken = default)
	{
		// The server answers the request before the program writes.
		await Task.Yield();
		await run(cancellationToken).ConfigureAwait(false);

		return new SshSessionExit { ExitStatus = 0 };
	}
}
