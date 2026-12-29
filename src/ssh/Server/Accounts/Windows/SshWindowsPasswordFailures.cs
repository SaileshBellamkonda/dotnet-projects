// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>Bounds the refused passwords of each account, so that guessing through this server locks no account out.</summary>
/// <remarks>
/// <para>
/// Every password that the system refuses counts toward the lockout threshold of the account. At most
/// <see cref="MOST"/> are handed to it within <see cref="Window"/>, those still being checked included, which is below the
/// thresholds that are usual (5 and more). A password that is accepted forgets the refusals. The bound is kept in memory,
/// for one server, and key logins are not affected.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
internal sealed class SshWindowsPasswordFailures(TimeProvider time)
{
	/// <summary>The most refused or running password checks of one account within <see cref="Window"/>.</summary>
	public const int MOST = 3;

	/// <summary>Gets how long a refusal counts.</summary>
	public static TimeSpan Window { get; } = TimeSpan.FromMinutes(30);

	private readonly Lock _gate = new();

	// By the identifier of the account, so that only accounts that exist take a place.
	private readonly Dictionary<string, (Queue<DateTimeOffset> Refused, int Running)> _accounts = new(StringComparer.Ordinal);

	/// <summary>Takes a place for one password check.</summary>
	/// <param name="account">The identifier of the account.</param>
	/// <returns><see langword="false"/> when no password of the account may be checked now.</returns>
	public bool TryBegin(string account)
	{
		lock (_gate)
		{
			(Queue<DateTimeOffset> refused, int running) = Find(account);

			if (refused.Count + running >= MOST)
			{
				return false;
			}

			_accounts[account] = (refused, running + 1);

			return true;
		}
	}

	/// <summary>Gives the place back.</summary>
	/// <param name="account">The identifier of the account.</param>
	/// <param name="accepted">Whether the password was accepted or refused; <see langword="null"/> when it was not checked.</param>
	public void End(string account, bool? accepted)
	{
		lock (_gate)
		{
			(Queue<DateTimeOffset> refused, int running) = Find(account);

			if (accepted == true)
			{
				refused.Clear();
			}
			else if (accepted == false)
			{
				refused.Enqueue(time.GetUtcNow());
			}

			running = Math.Max(0, running - 1);

			if (refused.Count == 0 && running == 0)
			{
				_ = _accounts.Remove(account);
			}
			else
			{
				_accounts[account] = (refused, running);
			}
		}
	}

	private (Queue<DateTimeOffset> Refused, int Running) Find(string account)
	{
		(Queue<DateTimeOffset> refused, int running) = _accounts.TryGetValue(account, out (Queue<DateTimeOffset>, int) found)
			? found
			: (new Queue<DateTimeOffset>(), 0);
		DateTimeOffset oldest = time.GetUtcNow() - Window;

		while (refused.TryPeek(out DateTimeOffset at) && at <= oldest)
		{
			_ = refused.Dequeue();
		}

		return (refused, running);
	}
}
