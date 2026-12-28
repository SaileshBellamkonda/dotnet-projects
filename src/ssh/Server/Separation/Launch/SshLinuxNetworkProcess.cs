// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A Linux network process that was started, and the channel to it.</summary>
/// <remarks>
/// <para>
/// The process is reaped as soon as it ends, whether or not anybody waits for it, so that none stays as a zombie. It was
/// started in a session of its own, so it leads a process group, and whatever it left there is killed with it: a signal
/// goes to the group, and only while the leader is not reaped, so neither identifier can have been given to another.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshLinuxNetworkProcess : SshNetworkProcess
{
	private static readonly TimeSpan FirstLook = TimeSpan.FromMilliseconds(1);
	private static readonly TimeSpan LongestPause = TimeSpan.FromMilliseconds(250);

	private readonly Lock _gate = new();
	private readonly Task<int> _exited;
	private bool _reaped;

	public SshLinuxNetworkProcess(int id, Stream channel, TimeSpan timeToClose = default)
		: base(timeToClose)
	{
		Id = id;
		Channel = channel;
		_exited = ReapAsync();
	}

	/// <inheritdoc/>
	public override int Id { get; }

	/// <inheritdoc/>
	public override Stream Channel { get; }

	/// <inheritdoc/>
	public override Task<int> Exited => _exited;

	/// <inheritdoc/>
	public override void Kill()
	{
		lock (_gate)
		{
			if (!_reaped)
			{
				_ = SshSeparationNative.Kill(-Id, SshSeparationNative.SIGKILL);
			}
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
