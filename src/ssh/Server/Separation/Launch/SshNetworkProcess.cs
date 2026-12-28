// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A network process that was started, and the channel to it.</summary>
/// <remarks>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal abstract class SshNetworkProcess : IAsyncDisposable
{
	// What a process that was told to go by the end of its channel has before it is killed.
	private static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

	private readonly TimeSpan _grace;

	protected SshNetworkProcess(TimeSpan timeToClose) => _grace = timeToClose > Grace ? timeToClose : Grace;

	/// <summary>Gets the process identifier.</summary>
	/// <value>Meaningful only while the process is not reaped.</value>
	public abstract int Id { get; }

	/// <summary>Gets the channel to the process.</summary>
	/// <value>This end of the channel.</value>
	public abstract Stream Channel { get; }

	/// <summary>Gets the end of the process.</summary>
	/// <value>
	/// Completes with its exit code. On Linux that is 128 plus the signal that ended it, or -1 when something else in this
	/// process reaped it first.
	/// </value>
	public abstract Task<int> Exited { get; }

	/// <summary>Says whether the process ended because it could not take the identity it was given.</summary>
	/// <param name="wait">How long to wait for its end.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when that is why it ended.</returns>
	public async Task<bool> RefusedIdentityAsync(TimeSpan wait)
	{
		try
		{
			return await Exited.WaitAsync(wait).ConfigureAwait(false) == SshServerProcess.IDENTITY_REFUSED;
		}
		catch (TimeoutException)
		{
			return false;
		}
	}

	/// <summary>Says how the process ended, for the message of a failed start.</summary>
	/// <param name="wait">How long to wait for its end.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a space and a sentence with the exit code, or nothing while it runs.</returns>
	public async Task<string> EndingAsync(TimeSpan wait)
	{
		try
		{
			int code = await Exited.WaitAsync(wait).ConfigureAwait(false);

			// Hexadecimal, as the status codes of Windows are written.
			return string.Create(CultureInfo.InvariantCulture, $" The process ended with exit code {code} (0x{code:X8}).");
		}
		catch (TimeoutException)
		{
			return string.Empty;
		}
	}

	/// <summary>Ends the process, and on Linux its group, at once.</summary>
	public abstract void Kill();

	/// <summary>Closes the channel, waits a short time for the process to end and kills it when it does not.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public virtual async ValueTask DisposeAsync()
	{
		await Channel.DisposeAsync().ConfigureAwait(false);

		try
		{
			_ = await Exited.WaitAsync(_grace).ConfigureAwait(false);
		}
		catch (TimeoutException)
		{
			Kill();
			_ = await Exited.ConfigureAwait(false);
		}
	}
}
