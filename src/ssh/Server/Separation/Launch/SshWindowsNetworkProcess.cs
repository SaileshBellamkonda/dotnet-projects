// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using Microsoft.Win32.SafeHandles;

namespace GoldBull.Ssh.Server.Separation.Launch;

/// <summary>A Windows network process that was started, its job and the channel to it.</summary>
/// <remarks>
/// <para>
/// The job holds the process and is closed only with this object or with this process, so the network process never
/// outlives its server.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsNetworkProcess : SshNetworkProcess
{
	private readonly Lock _gate = new();
	private readonly SafeProcessHandle _process;
	private readonly SafeFileHandle _job;
	private readonly Task<int> _exited;
	private bool _released;

	public SshWindowsNetworkProcess(SafeProcessHandle process, int id, SafeFileHandle job, Stream channel, TimeSpan timeToClose = default)
		: base(timeToClose)
	{
		_process = process;
		_job = job;
		Id = id;
		Channel = channel;
		_exited = WaitAsync();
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
			if (!_released)
			{
				_ = SshWindowsSeparationNative.TerminateJob(_job, 1);
			}
		}
	}

	/// <inheritdoc/>
	public override async ValueTask DisposeAsync()
	{
		await base.DisposeAsync().ConfigureAwait(false);

		lock (_gate)
		{
			_released = true;
			_job.Dispose();
			_process.Dispose();
		}
	}

	private async Task<int> WaitAsync()
	{
		using ManualResetEvent ended = new(initialState: false);
		ended.SafeWaitHandle = new SafeWaitHandle(_process.DangerousGetHandle(), ownsHandle: false);
		TaskCompletionSource signalled = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RegisteredWaitHandle wait = ThreadPool.RegisterWaitForSingleObject(
			ended,
			static (state, _) => ((TaskCompletionSource)state!).TrySetResult(),
			signalled,
			Timeout.Infinite,
			executeOnlyOnce: true);

		try
		{
			await signalled.Task.ConfigureAwait(false);
		}
		finally
		{
			_ = wait.Unregister(waitObject: null);
		}

		// The handle is released only after this task completed.
		return SshWindowsSeparationNative.GetExitCode(_process, out uint code) ? (int)code : -1;
	}
}
