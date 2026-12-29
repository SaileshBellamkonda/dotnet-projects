// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// Counts the calls into code of a consumer that run for one connection, so that its end can wait for them.
/// </summary>
/// <remarks>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshServerWork
{
	private readonly Lock _gate = new();
	private TaskCompletionSource? _idle;
	private int _running;

	/// <summary>Gets a task that completes when nothing that was counted so far is running.</summary>
	public Task Idle
	{
		get
		{
			lock (_gate)
			{
				return _running == 0
					? Task.CompletedTask
					: (_idle ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;
			}
		}
	}

	/// <summary>Counts one call until what is returned is disposed.</summary>
	public IDisposable Enter()
	{
		lock (_gate)
		{
			_running++;
		}

		return new Call(this);
	}

	private void Leave()
	{
		lock (_gate)
		{
			if (--_running == 0)
			{
				_idle?.TrySetResult();
				_idle = null;
			}
		}
	}

	private sealed class Call(SshServerWork owner) : IDisposable
	{
		private int _left;

		public void Dispose()
		{
			if (Interlocked.Exchange(ref _left, 1) == 0)
			{
				owner.Leave();
			}
		}
	}
}
