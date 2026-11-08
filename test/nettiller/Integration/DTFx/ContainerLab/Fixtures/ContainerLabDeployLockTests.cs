// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.ContainerLab.Testing;

namespace GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

/// <summary>
/// Hermetic tests of the machine-wide deploy lock (<c>ContainerLabDeployLock</c> and the <c>DeployLockGate</c> behind it). Several gates on the same file contend exactly like several processes do, so mutual exclusion is
/// proved inside one process. Every test uses its own temporary lock file and mutex name, never the shared machine-wide one, so a test can never wait for (or hold up) a live lab deployment in another process.
/// </summary>
[Collection(ContainerLabCollectionDefinition.NAME)]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ContainerLabDeployLockTests : IDisposable
{
	private static readonly TimeSpan _retry = TimeSpan.FromMilliseconds(20);

	private static readonly TimeSpan _generous = TimeSpan.FromSeconds(30);

	private readonly List<string> _files = [];

	private string NewPath()
	{
		string path = Path.Combine(Path.GetTempPath(), "nt-clab-lock-" + Guid.NewGuid().ToString("N") + ".lock");
		_files.Add(path);
		return path;
	}

	private static string NewMutexName() => "nt-clab-test-" + Guid.NewGuid().ToString("N");

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (string file in _files)
		{
			try
			{
				File.Delete(file);
			}
			catch (IOException)
			{
				// Best-effort cleanup of a temporary file.
			}
		}
	}

	/// <summary>
	/// Verifies the machine-wide lock file sits directly in the temp directory and not in the shared workdir base the Docker daemon creates as root, where an unprivileged process could not create it.
	/// </summary>
	[Fact]
	public void DefaultLockFilePath_IsADirectFileOfTheTempDirectory()
	{
		// Arrange / Act
		string path = ContainerLabDeployLock.DefaultLockFilePath;

		// Assert
		Assert.Equal(ContainerLabDeployLock.LOCK_FILE_NAME, Path.GetFileName(path));
		Assert.DoesNotContain("goldbull-containerlab" + Path.DirectorySeparatorChar, path, StringComparison.Ordinal);
		Assert.True(Directory.Exists(Path.GetDirectoryName(path)));
	}

	/// <summary>
	/// Verifies mutual exclusion across gates on the same file: while one holds the lock, another one's action does not start, and it starts once the first is done.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhileAnotherGateHoldsTheFile_WaitsUntilItIsReleased()
	{
		// Arrange
		string path = NewPath();
		DeployLockGate first = new(path, NewMutexName(), _retry);
		DeployLockGate second = new(path, NewMutexName(), _retry);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		bool secondRan = false;

		// Act
		Task holder = first.RunAsync(
			async () =>
			{
				entered.SetResult();
				await release.Task;
			},
			TestContext.Current.CancellationToken);
		await entered.Task.WaitAsync(_generous, TestContext.Current.CancellationToken);
		Task waiter = second.RunAsync(
			() =>
			{
				secondRan = true;
				return Task.CompletedTask;
			},
			TestContext.Current.CancellationToken);

		// The one thing a poll cannot prove is that something does NOT happen yet: observe for a while. It can only pass wrongly when the machine is too slow to do the wrong thing in time, never fail wrongly.
		await Task.Delay(300, TestContext.Current.CancellationToken);
		bool ranWhileHeld = secondRan;
		release.SetResult();
		await Task.WhenAll(holder, waiter).WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Assert
		Assert.False(ranWhileHeld);
		Assert.True(secondRan);
	}

	/// <summary>
	/// Verifies that many contenders across several gates never run at the same time, and that every one of them runs.
	/// </summary>
	[Fact]
	public async Task RunAsync_ManyContendersAcrossGates_NeverOverlap()
	{
		// Arrange
		string path = NewPath();
		DeployLockGate[] gates = [new(path, NewMutexName(), _retry), new(path, NewMutexName(), _retry), new(path, NewMutexName(), _retry)];
		int inside = 0;
		int maxInside = 0;
		int completed = 0;

		// Act
		IEnumerable<Task> contenders = Enumerable.Range(0, 9).Select(index => Task.Run(
			() => gates[index % gates.Length].RunAsync(
				async () =>
				{
					int now = Interlocked.Increment(ref inside);
					int seen;
					do
					{
						seen = Volatile.Read(ref maxInside);
					}
					while (now > seen && Interlocked.CompareExchange(ref maxInside, now, seen) != seen);

					await Task.Delay(15);
					_ = Interlocked.Decrement(ref inside);
					_ = Interlocked.Increment(ref completed);
				},
				TestContext.Current.CancellationToken),
			TestContext.Current.CancellationToken));
		await Task.WhenAll(contenders).WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, maxInside);
		Assert.Equal(9, completed);
	}

	/// <summary>
	/// Verifies that the action's result comes back and that the lock is released when the action throws, with the exception unchanged, so the next deploy is not blocked by a failed one.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheActionThrows_ReleasesTheLockAndRethrows()
	{
		// Arrange
		string path = NewPath();
		DeployLockGate first = new(path, NewMutexName(), _retry);
		DeployLockGate second = new(path, NewMutexName(), _retry);

		// Act
		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
			() => first.RunAsync<int>(() => throw new InvalidOperationException("deploy failed"), TestContext.Current.CancellationToken));
		int afterwards = await second.RunAsync(() => Task.FromResult(42), TestContext.Current.CancellationToken).WaitAsync(_generous, TestContext.Current.CancellationToken);
		int again = await first.RunAsync(() => Task.FromResult(7), TestContext.Current.CancellationToken).WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal("deploy failed", thrown.Message);
		Assert.Equal(42, afterwards);
		Assert.Equal(7, again);
	}

	/// <summary>
	/// Verifies that waiting for the lock is cancellable and that a cancelled wait leaves nothing behind: the gate that was cancelled can take the lock afterwards.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenCancelledWhileWaiting_ThrowsAndLeavesTheGateUsable()
	{
		// Arrange
		string path = NewPath();
		DeployLockGate holderGate = new(path, NewMutexName(), _retry);
		DeployLockGate waiterGate = new(path, NewMutexName(), _retry);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task holder = holderGate.RunAsync(
			async () =>
			{
				entered.SetResult();
				await release.Task;
			},
			TestContext.Current.CancellationToken);
		await entered.Task.WaitAsync(_generous, TestContext.Current.CancellationToken);
		using CancellationTokenSource cancel = new();

		// Act
		Task waiting = waiterGate.RunAsync(() => Task.CompletedTask, cancel.Token);
		await cancel.CancelAsync();
		await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
		release.SetResult();
		await holder.WaitAsync(_generous, TestContext.Current.CancellationToken);
		int afterwards = await waiterGate.RunAsync(() => Task.FromResult(1), TestContext.Current.CancellationToken).WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Assert
		Assert.Equal(1, afterwards);
	}

	/// <summary>
	/// Verifies that waiting gives up with a <see cref="TimeoutException"/> that names the lock when the holder does not let go within the acquire timeout, and that the abandoned wait does not block the gate.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheHolderNeverLetsGo_TimesOut()
	{
		// Arrange
		string path = NewPath();
		DeployLockGate holderGate = new(path, NewMutexName(), _retry);
		DeployLockGate waiterGate = new(path, NewMutexName(), _retry, acquireTimeout: TimeSpan.FromMilliseconds(300));
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task holder = holderGate.RunAsync(
			async () =>
			{
				entered.SetResult();
				await release.Task;
			},
			TestContext.Current.CancellationToken);
		await entered.Task.WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Act
		TimeoutException timeout = await Assert.ThrowsAsync<TimeoutException>(() => waiterGate.RunAsync(() => Task.CompletedTask, TestContext.Current.CancellationToken));
		release.SetResult();
		await holder.WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Assert
		Assert.Contains("deploy lock", timeout.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies the fallback: a lock file that can never be used (its directory does not exist) switches the gate to the named mutex, which still provides mutual exclusion and releases on exception.
	/// </summary>
	[Fact]
	public async Task RunAsync_WhenTheFileCannotBeUsed_FallsBackToTheNamedMutex()
	{
		// Arrange
		string unusable = Path.Combine(Path.GetTempPath(), "nt-clab-no-such-dir-" + Guid.NewGuid().ToString("N"), "deploy.lock");
		string mutexName = NewMutexName();
		DeployLockGate first = new(unusable, mutexName, _retry);
		DeployLockGate second = new(unusable, mutexName, _retry);
		TaskCompletionSource entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
		bool secondRan = false;

		// Act
		Task holder = first.RunAsync(
			async () =>
			{
				entered.SetResult();
				await release.Task;
			},
			TestContext.Current.CancellationToken);
		await entered.Task.WaitAsync(_generous, TestContext.Current.CancellationToken);
		Task waiter = second.RunAsync(
			() =>
			{
				secondRan = true;
				return Task.CompletedTask;
			},
			TestContext.Current.CancellationToken);
		await Task.Delay(300, TestContext.Current.CancellationToken);
		bool ranWhileHeld = secondRan;
		release.SetResult();
		await Task.WhenAll(holder, waiter).WaitAsync(_generous, TestContext.Current.CancellationToken);
		_ = await Assert.ThrowsAsync<InvalidOperationException>(() => first.RunAsync<int>(() => throw new InvalidOperationException("boom"), TestContext.Current.CancellationToken));
		int afterwards = await second.RunAsync(() => Task.FromResult(5), TestContext.Current.CancellationToken).WaitAsync(_generous, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(first.UsesMutex);
		Assert.True(second.UsesMutex);
		Assert.False(ranWhileHeld);
		Assert.True(secondRan);
		Assert.Equal(5, afterwards);
	}

	/// <summary>
	/// Verifies that the lock file is left in place after use (deleting a lock file would let two processes lock different inodes).
	/// </summary>
	[Fact]
	public async Task RunAsync_AfterUse_LeavesTheLockFileInPlace()
	{
		// Arrange
		string path = NewPath();
		DeployLockGate gate = new(path, NewMutexName(), _retry);

		// Act
		await gate.RunAsync(() => Task.CompletedTask, TestContext.Current.CancellationToken);

		// Assert
		Assert.True(File.Exists(path));
		Assert.False(gate.UsesMutex);
	}

	/// <summary>
	/// Verifies that the construction and the call reject missing parts.
	/// </summary>
	[Fact]
	public async Task Constructor_AndRunAsync_RejectMissingParts()
	{
		// Arrange / Act / Assert
		_ = Assert.ThrowsAny<ArgumentException>(() => new DeployLockGate(" ", "mutex"));
		_ = Assert.ThrowsAny<ArgumentException>(() => new DeployLockGate("/tmp/x.lock", ""));
		DeployLockGate gate = new(NewPath(), NewMutexName(), _retry);
		_ = await Assert.ThrowsAsync<ArgumentNullException>(() => gate.RunAsync((Func<Task>)null!, TestContext.Current.CancellationToken));
	}
}
