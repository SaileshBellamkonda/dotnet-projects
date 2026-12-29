// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Terminal;

/// <summary>Waits on one thread until descriptors of a program can be read or written.</summary>
/// <remarks>
/// <para>
/// A blocked read cannot be cancelled, and a process left behind can hold a stream open for good. A wait here can be
/// given up. Dispose it before the descriptors it waited on.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshLinuxDescriptorPoller : IDisposable
{
	private readonly Lock _gate = new();
	private readonly List<Wait> _waits = [];
	private readonly SafeFileHandle _wake;
	private readonly Thread _thread;
	private bool _stopped;

	public SshLinuxDescriptorPoller()
	{
		int descriptor = SshLinuxNative.EventDescriptor(0, SshLinuxNative.O_CLOEXEC | SshLinuxNative.O_NONBLOCK);

		if (descriptor < 0)
		{
			throw new IOException(Marshal.GetLastPInvokeErrorMessage());
		}

		_wake = new SafeFileHandle(descriptor, ownsHandle: true);
		_thread = new Thread(Run) { IsBackground = true, Name = "GoldBull.Ssh.Terminal.IO" };
		_thread.Start();
	}

	public async Task WaitAsync(SafeFileHandle descriptor, short events, CancellationToken cancellationToken)
	{
		Wait wait = new(descriptor, events);

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_stopped, this);
			_waits.Add(wait);
			Wake();
		}

		try
		{
			using CancellationTokenRegistration registration = cancellationToken.Register(
				static (state, token) => ((Wait)state!).Completion.TrySetCanceled(token),
				wait);
			await wait.Completion.Task.ConfigureAwait(false);
		}
		finally
		{
			lock (_gate)
			{
				if (_waits.Remove(wait) && !_stopped)
				{
					Wake();
				}
			}
		}
	}

	public void Dispose()
	{
		lock (_gate)
		{
			if (_wake.IsClosed)
			{
				return;
			}

			_stopped = true;
			Wake();
		}

		_thread.Join();
		_wake.Dispose();
	}

	// Called under the gate, so that the descriptor is still open.
	private void Wake()
	{
		Span<byte> one = stackalloc byte[8];
		MemoryMarshal.Write(one, 1UL);
		_ = SshLinuxNative.Write(_wake, one, one.Length);
	}

	private void Run()
	{
		Span<byte> count = stackalloc byte[8];

		while (true)
		{
			Wait[] waits;

			lock (_gate)
			{
				if (_stopped)
				{
					break;
				}

				waits = [.. _waits.Where(static wait => !wait.Completion.Task.IsCompleted)];
			}

			SshLinuxNative.PollDescriptor[] set = new SshLinuxNative.PollDescriptor[waits.Length + 1];
			set[0] = new() { Descriptor = (int)_wake.DangerousGetHandle(), Events = SshLinuxNative.POLLIN };

			for (int i = 0; i < waits.Length; i++)
			{
				set[i + 1] = new() { Descriptor = (int)waits[i].Descriptor.DangerousGetHandle(), Events = waits[i].Events };
			}

			if (SshLinuxNative.Poll(set, (nuint)set.Length, -1) < 0)
			{
				if (Marshal.GetLastPInvokeError() == SshLinuxNative.EINTR)
				{
					continue;
				}

				break;
			}

			if (set[0].Returned != 0)
			{
				_ = SshLinuxNative.Read(_wake, count, count.Length);
			}

			for (int i = 0; i < waits.Length; i++)
			{
				if (set[i + 1].Returned != 0)
				{
					_ = waits[i].Completion.TrySetResult();
				}
			}
		}

		lock (_gate)
		{
			_stopped = true;

			foreach (Wait wait in _waits)
			{
				_ = wait.Completion.TrySetException(new ObjectDisposedException(nameof(SshLinuxDescriptorPoller)));
			}
		}
	}

	private sealed class Wait(SafeFileHandle descriptor, short events)
	{
		public SafeFileHandle Descriptor => descriptor;

		public short Events => events;

		public TaskCompletionSource Completion { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
	}
}
