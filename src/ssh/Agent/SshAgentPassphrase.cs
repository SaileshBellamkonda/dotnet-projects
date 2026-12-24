// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// The lock of an agent.
/// </summary>
/// <remarks>
/// <para>
/// Only a digest of the passphrase is kept, and it is compared in constant time. Attempts to unlock are taken one at a
/// time across all connections, so that opening more connections does not shorten the delay.
/// </para>
/// <para>
/// Specification: RFC 9987 sections 5.7 and 10.
/// </para>
/// </remarks>
internal sealed class SshAgentPassphrase(TimeProvider time) : IDisposable
{
	private readonly SemaphoreSlim _turn = new(1, 1);
	private byte[]? _digest;
	private int _failures;

	public bool IsLocked => Volatile.Read(ref _digest) is not null;

	/// <summary>Locks, or returns <see langword="false"/> when the agent is locked already.</summary>
	public async ValueTask<bool> LockAsync(ReadOnlyMemory<byte> passphrase, CancellationToken cancellationToken)
	{
		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			if (_digest is not null)
			{
				return false;
			}

			Volatile.Write(ref _digest, SHA256.HashData(passphrase.Span));

			return true;
		}
		finally
		{
			_ = _turn.Release();
		}
	}

	/// <summary>Unlocks, or returns <see langword="false"/> after the delay of one more wrong passphrase.</summary>
	public async ValueTask<bool> UnlockAsync(ReadOnlyMemory<byte> passphrase, CancellationToken cancellationToken)
	{
		await _turn.WaitAsync(cancellationToken).ConfigureAwait(false);
		byte[] offered = SHA256.HashData(passphrase.Span);

		try
		{
			if (_digest is not { } expected)
			{
				return false;
			}

			if (!CryptographicOperations.FixedTimeEquals(offered, expected))
			{
				// Gap KEY-G21.
				await Task.Delay(TimeSpan.FromSeconds(++_failures), time, cancellationToken).ConfigureAwait(false);

				return false;
			}

			_failures = 0;
			Volatile.Write(ref _digest, null);
			CryptographicOperations.ZeroMemory(expected);

			return true;
		}
		finally
		{
			CryptographicOperations.ZeroMemory(offered);
			_ = _turn.Release();
		}
	}

	public void Dispose()
	{
		CryptographicOperations.ZeroMemory(_digest);
		_turn.Dispose();
	}
}
