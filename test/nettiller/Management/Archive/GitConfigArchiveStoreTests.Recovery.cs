// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;

namespace GoldBull.NetTiller.Management.Archive;

// Writes that are killed, held up by another writer or by a git that does not end, and a git that fails.
public sealed partial class GitConfigArchiveStoreTests
{
	private static readonly TimeSpan _patience = TimeSpan.FromSeconds(30);

	// The limit of a git process that hangs; Windows PowerShell, which stands in for it there, takes seconds to start
	private static readonly TimeSpan _hangLimit = TimeSpan.FromSeconds(OperatingSystem.IsWindows() ? 20 : 5);

	// A host that dies starts nothing more, so the hook throws from the given process on. What a killed git leaves behind is then put on disk by the test, and a
	// new store stands for the host after its restart.
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task AddAsync_AfterAWriteKilledAtAnyGitProcess_SucceedsAndKeepsTheHistory(bool hasEarlierVersion)
	{
		// Arrange
		ConfigArchiveEntry earlier = GitStoreSandbox.Entry();
		ConfigArchiveEntry entry = GitStoreSandbox.Entry(hash: 'b');
		int processes = 0;
		using (GitStoreSandbox counted = new())
		{
			if (hasEarlierVersion)
			{
				_ = await counted.CreateStore().AddAsync(earlier, Ct);
			}

			_ = await counted.CreateStore(_ => processes++).AddAsync(entry, Ct);
		}

		Assert.True(processes > 0, "No process was started for a write.");

		for (int killedAt = 1; killedAt <= processes; killedAt++)
		{
			using GitStoreSandbox sandbox = new();
			if (hasEarlierVersion)
			{
				_ = await sandbox.CreateStore().AddAsync(earlier, Ct);
			}

			int started = 0;
			int from = killedAt;
			GitConfigArchiveStore dying = sandbox.CreateStore(_ =>
			{
				if (++started >= from)
				{
					throw new InvalidOperationException("The host died.");
				}
			});
			_ = await Assert.ThrowsAnyAsync<Exception>(() => dying.AddAsync(entry, Ct));
			await LeaveWhatAKilledWriteLeavesAsync(sandbox);

			// Act
			GitConfigArchiveStore restarted = sandbox.CreateStore();
			ConfigArchiveAddResult result = await restarted.AddAsync(entry, Ct);

			// Assert
			IReadOnlyList<ConfigArchiveVersion> history = await restarted.ListAsync(entry.DeviceKey, entry.Source, 10, Ct);
			Assert.Equal(hasEarlierVersion ? [entry, earlier] : [entry], history.Select(static version => version.Entry));
			Assert.Equal(result.VersionId, history[0].VersionId);
			_ = await sandbox.GitAsync("fsck", "--full");
		}
	}

	// What a killed "git init" can leave: a directory that is not yet a repository.
	[Theory]
	[InlineData("")]
	[InlineData("config.lock")]
	[InlineData("HEAD.lock")]
	public async Task AddAsync_OverAHalfMadeRepository_Succeeds(string lockFile)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(lockFile);
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(key: "made-and-removed"), Ct);
		RemoveRepository();
		_ = Directory.CreateDirectory(Path.Combine(_sandbox.Repository, "objects"));
		if (lockFile.Length > 0)
		{
			await File.WriteAllBytesAsync(Path.Combine(_sandbox.Repository, lockFile), [], Ct);
		}

		// Act
		GitConfigArchiveStore store = _sandbox.CreateStore();
		ConfigArchiveAddResult added = await store.AddAsync(GitStoreSandbox.Entry(), Ct);

		// Assert
		Assert.Equal(added.VersionId, await _sandbox.GitAsync("rev-parse", GitConfigArchiveStore.BRANCH));
		Assert.Equal(["cmdb-100"], await store.ListDevicesAsync(Ct));
	}

	// The lock file is what another process holds while it writes. Its lock files are not left over, and must stay.
	[Fact]
	public async Task AddAsync_WhileAnotherWriterHoldsTheLock_WaitsAndRemovesNothing()
	{
		// Arrange
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		GitConfigArchiveStore store = _sandbox.CreateStore();
		string[] held = [Path.Combine(_sandbox.Root, GitConfigArchiveStore.INDEX_FILE + ".lock"), Path.Combine(_sandbox.Repository, "refs", "heads", "main.lock")];
		Task<ConfigArchiveAddResult> add;
		await using (FileStream other = new(Path.Combine(_sandbox.Root, GitConfigArchiveStore.LOCK_FILE), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
		{
			foreach (string path in held)
			{
				await File.WriteAllBytesAsync(path, [], Ct);
			}

			// Act
			add = store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct);
			Task first = await Task.WhenAny(add, Task.Delay(TimeSpan.FromSeconds(1), Ct));

			// Assert
			Assert.NotSame(add, first);
			Assert.All(held, static path => Assert.True(File.Exists(path), "A file of the writer that holds the lock was removed."));
		}

		ConfigArchiveAddResult result = await add.WaitAsync(_patience, Ct);
		Assert.Equal(ConfigArchiveAddStatus.Added, result.Status);
	}

	[Fact]
	public async Task AddAsync_CancelledWhileAnotherWriterHoldsTheLock_AddsNothing()
	{
		// Arrange
		ConfigArchiveAddResult first = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		GitConfigArchiveStore store = _sandbox.CreateStore();
		await using (FileStream other = new(Path.Combine(_sandbox.Root, GitConfigArchiveStore.LOCK_FILE), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
		{
			using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);
			cancel.CancelAfter(TimeSpan.FromMilliseconds(500));

			// Act and Assert
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), cancel.Token).WaitAsync(_patience, Ct));
		}

		Assert.Equal(first.VersionId, await _sandbox.GitAsync("rev-parse", GitConfigArchiveStore.BRANCH));
	}

	// Two stores share nothing in memory, so only the lock file keeps their writes apart, as it does for two processes.
	[Fact]
	public async Task AddAsync_FromTwoStoresOverOneRootAtOnce_KeepsOneLinearHistory()
	{
		// Arrange
		const int EACH = 6;
		GitConfigArchiveStore[] stores = [_sandbox.CreateStore(), _sandbox.CreateStore()];

		// Act
		ConfigArchiveAddResult[] results = await Task.WhenAll(stores.SelectMany((store, writer) => Enumerable.Range(0, EACH).Select(i => Task.Run(
			() => store.AddAsync(GitStoreSandbox.Entry(key: "cmdb-" + writer.ToString(CultureInfo.InvariantCulture) + "-" + i.ToString(CultureInfo.InvariantCulture)), Ct),
			Ct))));

		// Assert
		Assert.All(results, static result => Assert.Equal(ConfigArchiveAddStatus.Added, result.Status));
		Assert.Equal((2 * EACH).ToString(CultureInfo.InvariantCulture), await _sandbox.GitAsync("rev-list", "--count", GitConfigArchiveStore.BRANCH));
		Assert.Empty(await _sandbox.GitAsync("rev-list", "--merges", GitConfigArchiveStore.BRANCH));
		Assert.Equal(2 * EACH, (await stores[0].ListDevicesAsync(Ct)).Count);
		_ = await _sandbox.GitAsync("fsck", "--full");
	}

	[Fact]
	public async Task AddAsync_WhenGitDoesNotEnd_FailsAtTheTimeLimitAndEndsTheWholeProcessTree()
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "The child of the hung process is looked up in /proc or by its name on Windows.");
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		string child = Path.Combine(_sandbox.Folder, "child.pid");
		bool hang = true;
		GitConfigArchiveStore store = _sandbox.CreateStore(
			start =>
			{
				if (hang)
				{
					Hang(start, child);
				}
			},
			_hangLimit);

		try
		{
			// Act
			Task<ConfigArchiveAddResult> add = store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct);
			Task first = await Task.WhenAny(add, Task.Delay(_patience, Ct));

			// Assert
			Assert.Same(add, first);
			_ = await Assert.ThrowsAsync<TimeoutException>(() => add);
			await AssertEndedAsync(child);

			// Nothing stays locked behind the failed call.
			hang = false;
			Assert.Equal(ConfigArchiveAddStatus.Added, (await store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct).WaitAsync(_patience, Ct)).Status);
		}
		finally
		{
			EndLeftover(child);
		}
	}

	[Fact]
	public async Task GetLatestAsync_CancelledWhileGitDoesNotEnd_EndsWithACancellationAndEndsGit()
	{
		// Arrange
		Assert.SkipUnless(OperatingSystem.IsLinux() || OperatingSystem.IsWindows(), "The child of the hung process is looked up in /proc or by its name on Windows.");
		_ = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		string child = Path.Combine(_sandbox.Folder, "child.pid");
		GitConfigArchiveStore store = _sandbox.CreateStore(start => Hang(start, child));
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		try
		{
			// Act
			Task<ConfigArchiveVersion?> read = store.GetLatestAsync("cmdb-100", ConfigSource.Running, cancel.Token);
			for (int i = 0; i < 300 && !read.IsCompleted && !(File.Exists(child) && new FileInfo(child).Length > 0); i++)
			{
				await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
			}

			await cancel.CancelAsync();

			// Assert
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read.WaitAsync(_patience, Ct));
			await AssertEndedAsync(child);
		}
		finally
		{
			EndLeftover(child);
		}
	}

	// git prints the unknown option back, which stands for the paths and names that its messages can hold. A git that fails must also not read as an archive
	// without versions, which a drift report would show as a device without a baseline.
	[Fact]
	public async Task Store_WhenGitFails_ThrowsFixedTextAndReadsNothingAsEmpty()
	{
		// Arrange
		ConfigArchiveAddResult added = await _sandbox.CreateStore().AddAsync(GitStoreSandbox.Entry(), Ct);
		int started = 0;
		GitConfigArchiveStore store = _sandbox.CreateStore(start =>
		{
			started++;
			start.ArgumentList.Insert(0, "--no-such-option-LEAKED");
		});

		// Act and Assert
		await AssertFailsWithFixedTextAsync(() => store.AddAsync(GitStoreSandbox.Entry(hash: 'b'), Ct));
		await AssertFailsWithFixedTextAsync(() => store.GetLatestAsync("cmdb-100", ConfigSource.Running, Ct));
		await AssertFailsWithFixedTextAsync(() => store.GetAsync(added.VersionId, Ct));
		await AssertFailsWithFixedTextAsync(() => store.ListAsync("cmdb-100", ConfigSource.Running, 10, Ct));
		await AssertFailsWithFixedTextAsync(() => store.ListDevicesAsync(Ct));
		Assert.True(started >= 5, "A call answered without asking git.");
	}

	[Fact]
	public async Task AddAsync_WhenGitCannotStart_ThrowsFixedText()
	{
		// Arrange
		int started = 0;
		GitConfigArchiveStore store = _sandbox.CreateStore(start =>
		{
			started++;
			start.FileName = Path.Combine(_sandbox.Folder, "no-such-git-LEAKED");
		});

		// Act and Assert
		await AssertFailsWithFixedTextAsync(() => store.AddAsync(GitStoreSandbox.Entry(), Ct));
		Assert.True(started > 0, "Nothing was started.");
	}

	private static async Task AssertFailsWithFixedTextAsync(Func<Task> call)
	{
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(call);
		Assert.IsNotType<NotImplementedException>(failure);
		for (Exception? current = failure; current is not null; current = current.InnerException)
		{
			foreach (string value in (string[])["LEAKED", GitStoreSandbox.ROOT_NAME, "nettiller-config-archive-", "cmdb-100", "edge-1", "usage:"])
			{
				Assert.DoesNotContain(value, current.Message, StringComparison.OrdinalIgnoreCase);
			}
		}
	}

	private static async Task LeaveWhatAKilledWriteLeavesAsync(GitStoreSandbox sandbox)
	{
		string[] empty =
		[
			Path.Combine(sandbox.Root, GitConfigArchiveStore.INDEX_FILE + ".lock"),
			Path.Combine(sandbox.Repository, "HEAD.lock"),
			Path.Combine(sandbox.Repository, "config.lock"),
			Path.Combine(sandbox.Repository, "packed-refs.lock"),
			Path.Combine(sandbox.Repository, "refs", "heads", "main.lock"),
			Path.Combine(sandbox.Repository, "objects", "tmp_obj_killed"),
		];
		foreach (string path in empty)
		{
			if (Directory.Exists(Path.GetDirectoryName(path)))
			{
				await File.WriteAllBytesAsync(path, [], Ct);
			}
		}

		// A private index that was cut off in the middle.
		if (Directory.Exists(sandbox.Root))
		{
			await File.WriteAllTextAsync(Path.Combine(sandbox.Root, GitConfigArchiveStore.INDEX_FILE), "DIRC torn", Ct);
		}
	}

	private void RemoveRepository()
	{
		foreach (string file in Directory.EnumerateFiles(_sandbox.Repository, "*", SearchOption.AllDirectories))
		{
			File.SetAttributes(file, FileAttributes.Normal);
		}

		Directory.Delete(_sandbox.Repository, recursive: true);
	}

	// A shell that starts a child, writes its process id and waits for it: a time limit has to end both.
	// A shell that starts a child, writes its id to the file and waits for it
	private static void Hang(ProcessStartInfo start, string pidFile)
	{
		if (OperatingSystem.IsWindows())
		{
			start.FileName = Path.Combine(Environment.SystemDirectory, "WindowsPowerShell", "v1.0", "powershell.exe");
			start.ArgumentList.Clear();
			start.ArgumentList.Add("-NoProfile");
			start.ArgumentList.Add("-NonInteractive");
			start.ArgumentList.Add("-Command");
			start.ArgumentList.Add(
				"$child = Start-Process -FilePath ping.exe -ArgumentList '-n 600 127.0.0.1' -NoNewWindow -PassThru; "
				+ $"Set-Content -LiteralPath '{pidFile.Replace("'", "''", StringComparison.Ordinal)}' -Value $child.Id -NoNewline; $child.WaitForExit()");
			return;
		}

		start.FileName = "/bin/sh";
		start.ArgumentList.Clear();
		start.ArgumentList.Add("-c");
		start.ArgumentList.Add("sleep 600 & echo $! > \"$0\"; wait");
		start.ArgumentList.Add(pidFile);
	}

	private static async Task AssertEndedAsync(string pidFile)
	{
		int id = int.Parse(await File.ReadAllTextAsync(pidFile, Ct), CultureInfo.InvariantCulture);
		for (int i = 0; i < 50 && IsRunning(id); i++)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), Ct);
		}

		Assert.False(IsRunning(id), "A child of the process that hung is still running.");
	}

	// The command line tells the sleep of this test from another process that was later given the same id; a process that has ended has none.
	private static bool IsRunning(int id)
	{
		if (OperatingSystem.IsWindows())
		{
			// The name tells the ping of this test from most other processes that could be given the same id
			try
			{
				using Process process = Process.GetProcessById(id);
				return !process.HasExited && process.ProcessName.Equals("ping", StringComparison.OrdinalIgnoreCase);
			}
			catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
			{
				return false;
			}
		}

		try
		{
			return File.ReadAllText("/proc/" + id.ToString(CultureInfo.InvariantCulture) + "/cmdline").StartsWith("sleep\0600\0", StringComparison.Ordinal);
		}
		catch (IOException)
		{
			return false;
		}
	}

	private static void EndLeftover(string pidFile)
	{
		if (File.Exists(pidFile) && int.TryParse(File.ReadAllText(pidFile), NumberStyles.Integer, CultureInfo.InvariantCulture, out int id) && IsRunning(id))
		{
			using Process leftover = Process.GetProcessById(id);
			leftover.Kill();
		}
	}
}
