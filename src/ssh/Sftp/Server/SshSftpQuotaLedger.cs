// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>
/// A ledger in the memory of one server.
/// </summary>
/// <remarks>
/// <para>
/// The first time a user is asked about, what is below the home folder of the user's file system is counted, whoever put
/// it there: where users share a folder, each of them is counted all of it. Files, links and folders are entries and
/// count alike. From then on only what goes through the server is counted. An entry or a folder below the home folder
/// that cannot be listed or looked at is left out of that first count. When the home folder itself cannot be listed,
/// the user is not counted: the change that asked fails, and the next counts anew. The count of a user with a session is kept; of those without one,
/// the last 1024 are, and an older one is counted anew when the user comes back. So is one whose session could not say
/// what it freed, once none of theirs is left.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshSftpQuotaLedger : ISshSftpQuotaLedger
{
	private const int MOST_IDLE = 1024;

	private readonly Lock _gate = new();
	private readonly Dictionary<string, Account> _accounts = new(StringComparer.Ordinal);

	// The accounts nobody holds, the one unused the longest first.
	private readonly LinkedList<Account> _idle = new();

	/// <inheritdoc/>
	public async ValueTask<bool> TryChangeAsync(
		string userName,
		ISshSftpFileSystem files,
		SshSftpUsage change,
		SshSftpUsage limit,
		CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(files);
		Account account = Hold(userName);

		try
		{
			await account.CountAsync(files, cancellationToken).ConfigureAwait(false);

			lock (account)
			{
				SshSftpUsage held = account.Usage;

				if ((change.Bytes > 0 && change.Bytes > limit.Bytes - held.Bytes) || (change.Files > 0 && change.Files > limit.Files - held.Files))
				{
					return false;
				}

				account.Usage = new SshSftpUsage(Added(held.Bytes, change.Bytes), Added(held.Files, change.Files));

				return true;
			}
		}
		finally
		{
			Release(account);
		}
	}

	/// <inheritdoc/>
	public async ValueTask<SshSftpUsage> GetUsageAsync(string userName, ISshSftpFileSystem files, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		ArgumentNullException.ThrowIfNull(files);
		Account account = Hold(userName);

		try
		{
			await account.CountAsync(files, cancellationToken).ConfigureAwait(false);

			lock (account)
			{
				return account.Usage;
			}
		}
		finally
		{
			Release(account);
		}
	}

	/// <summary>Keeps the count of a user while a session of theirs lasts.</summary>
	internal IDisposable Join(string userName)
	{
		Account account = Hold(userName);

		return new Holding(() => Release(account));
	}

	/// <summary>Counts a user with a session anew when the last of their sessions has ended.</summary>
	/// <remarks>Not before: a change under way is counted and not yet on the disk.</remarks>
	internal void CountAnewLater(string userName)
	{
		lock (_gate)
		{
			if (_accounts.TryGetValue(userName, out Account? account))
			{
				account.Stale = true;
			}
		}
	}

	private Account Hold(string userName)
	{
		lock (_gate)
		{
			if (!_accounts.TryGetValue(userName, out Account? account))
			{
				account = new Account(userName);
				_accounts.Add(userName, account);
			}
			else if (account.Holders == 0)
			{
				_idle.Remove(account.Node);
			}

			account.Holders++;

			return account;
		}
	}

	private void Release(Account account)
	{
		lock (_gate)
		{
			if (--account.Holders > 0)
			{
				return;
			}

			if (account.Stale)
			{
				account.Forget();
			}

			_idle.AddLast(account.Node);

			if (_idle.Count > MOST_IDLE)
			{
				Account oldest = _idle.First!.Value;
				_idle.RemoveFirst();
				_ = _accounts.Remove(oldest.UserName);
				oldest.Dispose();
			}
		}
	}

	// A count never goes below nothing, and stays at the largest number rather than wrapping.
	private static long Added(long held, long change) => change > long.MaxValue - held ? long.MaxValue : Math.Max(0, held + change);

	// Given back once, however often it is disposed of.
	private sealed class Holding(Action release) : IDisposable
	{
		private Action? _release = release;

		public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
	}

	private sealed class Account : IDisposable
	{
		private readonly SemaphoreSlim _counting = new(1);
		private bool _counted;

		public Account(string userName)
		{
			UserName = userName;
			Node = new LinkedListNode<Account>(this);
		}

		public string UserName { get; }

		public LinkedListNode<Account> Node { get; }

		public int Holders { get; set; }

		/// <summary>Gets or sets a value that indicates whether the count is wrong and to be made again.</summary>
		public bool Stale { get; set; }

		/// <summary>Gets or sets what the user holds, under the lock of this account.</summary>
		public SshSftpUsage Usage { get; set; }

		public void Dispose() => _counting.Dispose();

		// Only while nobody holds the account, so that no count is under way.
		public void Forget()
		{
			_counted = false;
			Stale = false;
		}

		// Once, by whoever asks first; the others wait. A count that fails or is given up is made by the next.
		public async ValueTask CountAsync(ISshSftpFileSystem files, CancellationToken cancellationToken)
		{
			await _counting.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				if (!_counted)
				{
					Usage = await BelowAsync(files, cancellationToken).ConfigureAwait(false);
					_counted = true;
				}
			}
			finally
			{
				_ = _counting.Release();
			}
		}

		// Links are counted and not followed. A folder counts from the listing it is in, whether it can be listed or not.
		private static async ValueTask<SshSftpUsage> BelowAsync(ISshSftpFileSystem files, CancellationToken cancellationToken)
		{
			long bytes = 0;
			long count = 0;
			Stack<string> folders = new([files.HomeDirectory]);

			while (folders.TryPop(out string? folder))
			{
				try
				{
					ISshSftpDirectory listing = await files.OpenDirectoryAsync(folder, cancellationToken).ConfigureAwait(false);

					await using (listing.ConfigureAwait(false))
					{
						await foreach (SshSftpEntry entry in listing.ReadEntriesAsync(cancellationToken).ConfigureAwait(false))
						{
							if (entry.Name is "." or ".." || entry.Name.Contains('/', StringComparison.Ordinal))
							{
								continue;
							}

							string path = $"{folder.TrimEnd('/')}/{entry.Name}";
							SshSftpAttributes found = await DescribedAsync(files, path, entry.Attributes, cancellationToken).ConfigureAwait(false);
							count = Added(count, 1);

							if (found.Type == SshSftpFileType.Directory)
							{
								folders.Push(path);
							}
							else
							{
								bytes = Added(bytes, SshSftpQuotaFileSystem.BytesOf(found));
							}
						}
					}
				}
				// A home folder that cannot be listed says nothing of what the user holds, so that failure is the count's.
				catch (Exception exception) when (folder != files.HomeDirectory && IsLeftOut(exception, cancellationToken))
				{
					// What cannot be listed cannot be counted, and a count that failed would be made at every change.
				}
			}

			return new SshSftpUsage(bytes, count);
		}

		// What a listing does not say is asked for. An entry that cannot be read counts without bytes.
		private static async ValueTask<SshSftpAttributes> DescribedAsync(
			ISshSftpFileSystem files,
			string path,
			SshSftpAttributes listed,
			CancellationToken cancellationToken)
		{
			if (listed.Type is not (null or SshSftpFileType.Unknown))
			{
				return listed;
			}

			try
			{
				return await files.GetAttributesAsync(path, cancellationToken).ConfigureAwait(false);
			}
			catch (Exception exception) when (IsLeftOut(exception, cancellationToken))
			{
				return new SshSftpAttributes();
			}
		}

		// Whatever the file system fails with, but not the giving up of the count.
		private static bool IsLeftOut(Exception exception, CancellationToken cancellationToken) =>
			exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested;
	}
}
