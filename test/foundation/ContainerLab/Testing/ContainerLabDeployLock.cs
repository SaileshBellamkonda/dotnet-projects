// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ContainerLab.Testing;

/// <summary>
/// A machine-wide lock around the DEPLOY of a containerlab lab, so test processes never deploy labs on the same Docker daemon at the same moment: the one thing the
/// per-assembly xUnit collections cannot serialize, because <c>ContainerLab.Tests</c> and <c>NetTiller.Integration.Workflow.Tests</c>
/// run as separate processes. The lock is insurance: the helper's bind-mount race is fixed at its root cause (docs/dev/containerlab/testing.md section 15), but simultaneous SR Linux or VyOS deploys still compete for one daemon's CPU and memory.
/// </summary>
/// <remarks>
/// <para>
/// This type lives in the <c>ContainerLab.Testing</c> library and is shared with the test projects that need it through <c>InternalsVisibleTo</c>; it therefore depends on nothing but the base class library and
/// has no ContainerLab types. A test wraps ONLY the deploy call, never its body: <c>await ContainerLabDeployLock.RunAsync(() =&gt; ContainerLabEnvironment.DeployAsync(...), token)</c>.
/// </para>
/// <para>
/// The lock is a file, <see cref="DefaultLockFilePath"/>, opened with <see cref="FileShare.None"/> (the operating system's advisory <c>flock</c> on Unix, a sharing violation on Windows):
/// the holder's process ending releases it, so a crashed run never leaves a stale lock, and the file is never deleted (deleting a lock file lets two processes each hold a "lock" on a different
/// inode). It sits directly in the temp directory, NOT in the ContainerLab shared workdir base (<c>/tmp/goldbull-containerlab/</c>): the Docker daemon creates that directory as root, so
/// an unprivileged test process cannot create files in it. If the file cannot be used at all, a named <see cref="Mutex"/> serves instead (held on a dedicated thread, because a mutex must be
/// released by the thread that acquired it, which an <see langword="await"/> does not guarantee).
/// </para>
/// </remarks>
internal static class ContainerLabDeployLock
{
	/// <summary>The name of the lock file, directly under the temp directory.</summary>
	internal const string LOCK_FILE_NAME = "goldbull-containerlab.deploy.lock";

	/// <summary>The name of the fallback mutex.</summary>
	internal const string MUTEX_NAME = "goldbull-containerlab-deploy";

	private static readonly string _defaultLockFilePath = Path.Combine(OperatingSystem.IsWindows() ? Path.GetTempPath() : "/tmp", LOCK_FILE_NAME);

	private static readonly DeployLockGate _shared = new(_defaultLockFilePath, MUTEX_NAME);

	/// <summary>Gets the path of the lock file every process of the machine uses (a fixed <c>/tmp</c> path on Unix, so a changed <c>TMPDIR</c> cannot split the lock).</summary>
	/// <value>An absolute path.</value>
	internal static string DefaultLockFilePath => _defaultLockFilePath;

	/// <summary>Runs <paramref name="action"/> (a deploy) while holding the machine-wide deploy lock; the lock is released whether the action completes, throws or is cancelled.</summary>
	/// <typeparam name="T">The result type of the action.</typeparam>
	/// <param name="action">The deploy. Wrap only the deploy call, never a whole test body.</param>
	/// <param name="cancellationToken">A token that abandons WAITING for the lock (the action's own token is its closure's business).</param>
	/// <returns>The action's result.</returns>
	/// <exception cref="TimeoutException">The lock could not be taken within the acquire timeout of the shared gate (20 minutes).</exception>
	internal static Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default) => _shared.RunAsync(action, cancellationToken);

	/// <summary>Runs <paramref name="action"/> (a deploy) while holding the machine-wide deploy lock.</summary>
	/// <param name="action">The deploy. Wrap only the deploy call, never a whole test body.</param>
	/// <param name="cancellationToken">A token that abandons WAITING for the lock.</param>
	/// <returns>A task that completes when the action has finished and the lock is released.</returns>
	/// <exception cref="TimeoutException">The lock could not be taken within the acquire timeout of the shared gate (20 minutes).</exception>
	internal static Task RunAsync(Func<Task> action, CancellationToken cancellationToken = default) => _shared.RunAsync(action, cancellationToken);
}

/// <summary>
/// One lock on one file (and one fallback mutex name): the machinery behind <see cref="ContainerLabDeployLock"/>. Several instances on the same path contend exactly like several processes
/// do, which is how the hermetic tests exercise the cross-process behaviour inside one process.
/// </summary>
/// <remarks>
/// Within one instance waiters queue on a <see cref="SemaphoreSlim"/> so only one of them polls the file. The file is opened with <see cref="FileShare.None"/> and the open is retried every
/// retry delay while another holder has it (a plain <see cref="IOException"/>); an open that cannot work at all (permission denied, missing directory) switches this instance to the named mutex for good.
/// </remarks>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The only disposable field is a SemaphoreSlim that holds no unmanaged resource unless its wait handle is requested, which this class never does; the shared gate lives as long as the process.")]
internal sealed class DeployLockGate
{
	private static readonly TimeSpan _defaultRetryDelay = TimeSpan.FromMilliseconds(250);

	private static readonly TimeSpan _defaultAcquireTimeout = TimeSpan.FromMinutes(20);

	private readonly string _path;

	private readonly string _mutexName;

	private readonly TimeSpan _retryDelay;

	private readonly TimeSpan _acquireTimeout;

	private readonly SemaphoreSlim _inProcess = new(1, 1);

	private volatile bool _useMutex;

	/// <summary>Initializes a new instance of the <see cref="DeployLockGate"/> class.</summary>
	/// <param name="path">The lock file.</param>
	/// <param name="mutexName">The name of the fallback mutex.</param>
	/// <param name="retryDelay">The delay between two attempts to take a lock another holder has; <see langword="null"/> for 250 milliseconds.</param>
	/// <param name="acquireTimeout">The longest wait for the lock; <see langword="null"/> for 20 minutes (a deploy takes seconds to a minute or two, even behind several others).</param>
	internal DeployLockGate(string path, string mutexName, TimeSpan? retryDelay = null, TimeSpan? acquireTimeout = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(path);
		ArgumentException.ThrowIfNullOrWhiteSpace(mutexName);

		_path = path;
		_mutexName = mutexName;
		_retryDelay = retryDelay ?? _defaultRetryDelay;
		_acquireTimeout = acquireTimeout ?? _defaultAcquireTimeout;
	}

	/// <summary>Gets whether this instance gave up on the lock file and uses the named mutex.</summary>
	/// <value><see langword="true"/> after the first open of the lock file that could not work at all.</value>
	internal bool UsesMutex => _useMutex;

	/// <summary>Runs an action while holding the lock.</summary>
	/// <typeparam name="T">The result type of the action.</typeparam>
	/// <param name="action">The action.</param>
	/// <param name="cancellationToken">A token that abandons waiting for the lock.</param>
	/// <returns>The action's result.</returns>
	/// <exception cref="TimeoutException">The lock could not be taken within the acquire timeout.</exception>
	internal async Task<T> RunAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(action);

		await using IAsyncDisposable held = await AcquireAsync(cancellationToken).ConfigureAwait(false);
		return await action().ConfigureAwait(false);
	}

	/// <summary>Runs an action while holding the lock.</summary>
	/// <param name="action">The action.</param>
	/// <param name="cancellationToken">A token that abandons waiting for the lock.</param>
	/// <returns>A task that completes when the action has finished and the lock is released.</returns>
	/// <exception cref="TimeoutException">The lock could not be taken within the acquire timeout.</exception>
	internal async Task RunAsync(Func<Task> action, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(action);

		await using IAsyncDisposable held = await AcquireAsync(cancellationToken).ConfigureAwait(false);
		await action().ConfigureAwait(false);
	}

	private async Task<IAsyncDisposable> AcquireAsync(CancellationToken cancellationToken)
	{
		using CancellationTokenSource timeout = new(_acquireTimeout);
		using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
		try
		{
			await _inProcess.WaitAsync(linked.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			throw new TimeoutException($"Timed out after {_acquireTimeout.TotalSeconds:F0} s waiting for the containerlab deploy lock ({_path}).");
		}

		try
		{
			IAsyncDisposable crossProcess = await AcquireCrossProcessAsync(linked.Token, cancellationToken).ConfigureAwait(false);
			return new Held(crossProcess, _inProcess);
		}
		catch
		{
			_ = _inProcess.Release();
			throw;
		}
	}

	private async Task<IAsyncDisposable> AcquireCrossProcessAsync(CancellationToken linked, CancellationToken caller)
	{
		IOException? contention = null;
		try
		{
			while (!_useMutex)
			{
				try
				{
					return new FileHold(new FileStream(_path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, bufferSize: 1));
				}
				catch (Exception ex) when (ex is UnauthorizedAccessException or DirectoryNotFoundException or PathTooLongException or NotSupportedException)
				{
					// This file can never work for this process: serve the lock with the named mutex instead, from now on.
					_useMutex = true;
				}
				catch (IOException ex) when (ex.GetType() == typeof(IOException))
				{
					// Another holder has the file (a sharing violation): wait and try again.
					contention = ex;
					await Task.Delay(_retryDelay, linked).ConfigureAwait(false);
				}
			}

			return await MutexHold.AcquireAsync(_mutexName, _retryDelay, linked).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (!caller.IsCancellationRequested)
		{
			throw new TimeoutException($"Timed out after {_acquireTimeout.TotalSeconds:F0} s waiting for the containerlab deploy lock ({(_useMutex ? "mutex " + _mutexName : _path)}).", contention);
		}
	}

	/// <summary>The lock as the caller sees it: releasing it releases the cross-process lock first, then lets the next waiter of this instance go.</summary>
	private sealed class Held(IAsyncDisposable crossProcess, SemaphoreSlim inProcess) : IAsyncDisposable
	{
		public async ValueTask DisposeAsync()
		{
			try
			{
				await crossProcess.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				_ = inProcess.Release();
			}
		}
	}

	/// <summary>The open lock file; closing it releases the operating system's lock. The file stays.</summary>
	private sealed class FileHold(FileStream stream) : IAsyncDisposable
	{
		public ValueTask DisposeAsync() => stream.DisposeAsync();
	}

	/// <summary>A named mutex held by a dedicated thread, because a mutex must be released by the thread that took it.</summary>
	private sealed class MutexHold : IAsyncDisposable
	{
		private readonly ManualResetEventSlim _release = new(false);

		private readonly TaskCompletionSource _acquired = new(TaskCreationOptions.RunContinuationsAsynchronously);

		private readonly Thread _thread;

		private MutexHold(string name, TimeSpan retryDelay, CancellationToken cancellationToken)
		{
			_thread = new Thread(() => Hold(name, retryDelay, cancellationToken)) { IsBackground = true, Name = "containerlab-deploy-lock" };
		}

		internal static async Task<IAsyncDisposable> AcquireAsync(string name, TimeSpan retryDelay, CancellationToken cancellationToken)
		{
			MutexHold hold = new(name, retryDelay, cancellationToken);
			hold._thread.Start();
			try
			{
				await hold._acquired.Task.ConfigureAwait(false);
			}
			catch
			{
				await hold.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			return hold;
		}

		public async ValueTask DisposeAsync()
		{
			_release.Set();
			await Task.Run(_thread.Join).ConfigureAwait(false);
			_release.Dispose();
		}

		[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "The thread cannot throw to anyone: whatever goes wrong creating or waiting on the mutex is handed to the awaiting caller through the task completion source.")]
		private void Hold(string name, TimeSpan retryDelay, CancellationToken cancellationToken)
		{
			Mutex? mutex = null;
			bool owned = false;
			try
			{
				mutex = new Mutex(false, name);
				while (!owned)
				{
					if (cancellationToken.IsCancellationRequested)
					{
						_ = _acquired.TrySetCanceled(cancellationToken);
						return;
					}

					try
					{
						owned = mutex.WaitOne(retryDelay);
					}
					catch (AbandonedMutexException)
					{
						// The previous owner's process ended while holding it: the mutex is ours now.
						owned = true;
					}
				}

				_ = _acquired.TrySetResult();
				_release.Wait(CancellationToken.None);
			}
			catch (Exception ex)
			{
				_ = _acquired.TrySetException(ex);
			}
			finally
			{
				if (owned)
				{
					mutex?.ReleaseMutex();
				}

				mutex?.Dispose();
			}
		}
	}
}
