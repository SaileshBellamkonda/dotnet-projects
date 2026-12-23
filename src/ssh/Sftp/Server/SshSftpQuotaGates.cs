// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Server;

/// <summary>What orders the changes of the sessions of one user that could spoil each other's count.</summary>
/// <remarks>
/// <para>
/// What a change adds or frees is worked out from the size a file has, so looking, counting and changing have to be one
/// step for one name. A change of a name holds that name alone, and changes of other names go on beside it. Making a
/// file smaller and giving it a further name count for every name the file has, which only the disk knows, so they pass
/// alone: after every change under way and before any further one. The gate of a user is gone with their last session.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed class SshSftpQuotaGates
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, Lease> _leases = new(StringComparer.Ordinal);

	/// <summary>Gets the gate of a user for a session, which gives it back by disposing of it.</summary>
	public Lease Join(string userName)
	{
		lock (_gate)
		{
			if (!_leases.TryGetValue(userName, out Lease? lease))
			{
				lease = new Lease(this, userName);
				_leases.Add(userName, lease);
			}

			lease.Sessions++;

			return lease;
		}
	}

	// Without the token where nothing has to be waited for, so that a session that is over still gets what is free.
	private static async ValueTask TakeAsync(SemaphoreSlim semaphore, CancellationToken cancellationToken)
	{
		if (!await semaphore.WaitAsync(0, CancellationToken.None).ConfigureAwait(false))
		{
			await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
	}

	internal sealed class Lease(SshSftpQuotaGates gates, string userName) : IDisposable
	{
		// Passed through by a change of names, and kept by one that has to be alone, so that it is not kept waiting.
		private readonly SemaphoreSlim _turn = new(1);
		private readonly Lock _state = new();
		private readonly Dictionary<string, Name> _names = new(StringComparer.Ordinal);
		private int _beside;
		private TaskCompletionSource? _quiet;

		public int Sessions { get; set; }

		/// <summary>Holds names, which other changes of them wait for.</summary>
		/// <returns>What gives the names back when it is disposed of.</returns>
		public async ValueTask<IDisposable> HoldAsync(CancellationToken cancellationToken, params string[] names)
		{
			await TakeAsync(_turn, cancellationToken).ConfigureAwait(false);

			lock (_state)
			{
				_beside++;
			}

			_ = _turn.Release();
			List<string> taken = [];

			try
			{
				// Always in one order, so that two changes cannot wait for each other.
				foreach (string name in names.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
				{
					await TakeNameAsync(name, cancellationToken).ConfigureAwait(false);
					taken.Add(name);
				}
			}
			catch
			{
				Give(taken);

				throw;
			}

			return new Held(() => Give(taken));
		}

		/// <summary>Waits until no change is under way and keeps every further one out.</summary>
		/// <returns>What lets them in again when it is disposed of.</returns>
		public async ValueTask<IDisposable> AloneAsync(CancellationToken cancellationToken)
		{
			await TakeAsync(_turn, cancellationToken).ConfigureAwait(false);
			Task quiet;

			lock (_state)
			{
				_quiet = _beside == 0 ? null : new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
				quiet = _quiet?.Task ?? Task.CompletedTask;
			}

			try
			{
				await quiet.WaitAsync(cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				_ = _turn.Release();

				throw;
			}

			return new Held(() => _turn.Release());
		}

		public void Dispose()
		{
			lock (gates._gate)
			{
				if (--Sessions == 0)
				{
					_ = gates._leases.Remove(userName);
					_turn.Dispose();
				}
			}
		}

		private async ValueTask TakeNameAsync(string name, CancellationToken cancellationToken)
		{
			Name? held;

			lock (_state)
			{
				if (!_names.TryGetValue(name, out held))
				{
					held = new Name();
					_names.Add(name, held);
				}

				held.Users++;
			}

			try
			{
				await TakeAsync(held.Gate, cancellationToken).ConfigureAwait(false);
			}
			catch
			{
				Forget(name, held);

				throw;
			}
		}

		private void Give(List<string> names)
		{
			foreach (string name in names)
			{
				Name held;

				lock (_state)
				{
					held = _names[name];
				}

				_ = held.Gate.Release();
				Forget(name, held);
			}

			lock (_state)
			{
				if (--_beside == 0)
				{
					_ = _quiet?.TrySetResult();
				}
			}
		}

		// Gone with the last change that holds or waits for it.
		private void Forget(string name, Name held)
		{
			lock (_state)
			{
				if (--held.Users == 0)
				{
					_ = _names.Remove(name);
					held.Gate.Dispose();
				}
			}
		}

		[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "Forget disposes it.")]
		private sealed class Name
		{
			public SemaphoreSlim Gate { get; } = new(1);

			public int Users { get; set; }
		}

		// Given back once.
		private sealed class Held(Action release) : IDisposable
		{
			private Action? _release = release;

			public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke();
		}
	}
}
