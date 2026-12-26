// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A network process that was started, and the channel to it.</summary>
/// <remarks>
/// <para>
/// The process is reaped as soon as it ends, whether or not anybody waits for it, so that none stays as a zombie. It was
/// started in a session of its own, so it leads a process group, and whatever it left there is killed with it: a signal
/// goes to the group, and only while the leader is not reaped, so neither identifier can have been given to another.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshNetworkProcess : IAsyncDisposable
{
	private static readonly TimeSpan FirstLook = TimeSpan.FromMilliseconds(1);
	private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(250);

	// What a process that was told to go by the end of its channel has before it is killed.
	private static readonly TimeSpan Grace = TimeSpan.FromSeconds(5);

	private readonly Lock _gate = new();
	private readonly TimeSpan _grace;
	private bool _reaped;

	public SshNetworkProcess(int id, Stream channel, TimeSpan timeToClose = default)
	{
		_grace = timeToClose > Grace ? timeToClose : Grace;
		Id = id;
		Channel = channel;
		Exited = ReapAsync();
	}

	/// <summary>Gets the process identifier.</summary>
	/// <value>Meaningful only while the process is not reaped.</value>
	public int Id { get; }

	/// <summary>Gets the channel to the process.</summary>
	/// <value>This end of the socket pair.</value>
	public Stream Channel { get; }

	/// <summary>Gets the end of the process.</summary>
	/// <value>
	/// Completes with its exit code, 128 plus the signal that ended it, or -1 when something else in this process reaped
	/// it first.
	/// </value>
	public Task<int> Exited { get; }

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

	/// <summary>Ends the process and its group at once.</summary>
	public void Kill()
	{
		lock (_gate)
		{
			if (!_reaped)
			{
				_ = SshSeparationNative.Kill(-Id, SshSeparationNative.SIGKILL);
			}
		}
	}

	/// <summary>Closes the channel, waits a short time for the process to end and kills it when it does not.</summary>
	/// <returns>A <see cref="ValueTask"/> that represents the operation.</returns>
	public async ValueTask DisposeAsync()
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

	// Looks without reaping. Nothing is filled in while the process runs.
	private bool HasEnded()
	{
		Span<int> information = stackalloc int[32];
		information.Clear();

		return SshSeparationNative.WaitIdentified(
			SshSeparationNative.P_PID,
			Id,
			information,
			SshSeparationNative.WEXITED | SshSeparationNative.WNOHANG | SshSeparationNative.WNOWAIT) == 0 && information[0] != 0;
	}

	private async Task<int> ReapAsync()
	{
		TimeSpan pause = FirstLook;

		while (true)
		{
			lock (_gate)
			{
				if (HasEnded())
				{
					// Before it is reaped, which would free the identifier of the group.
					_ = SshSeparationNative.Kill(-Id, SshSeparationNative.SIGKILL);
				}

				int result = SshSeparationNative.WaitProcess(Id, out int status, SshSeparationNative.WNOHANG);

				if (result == Id)
				{
					_reaped = true;

					return (status & 0x7F) == 0 ? (status >> 8) & 0xFF : 128 + (status & 0x7F);
				}

				if (result < 0 && Marshal.GetLastPInvokeError() != SshSeparationNative.EINTR)
				{
					_reaped = true;

					return -1;
				}
			}

			await Task.Delay(pause).ConfigureAwait(false);
			pause = pause * 2 < LongestPause ? pause * 2 : LongestPause;
		}
	}
}
