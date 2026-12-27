// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;

using Microsoft.Win32.SafeHandles;

using static GoldBull.Ssh.Server.Accounts.Windows.SshWindowsAccountsNative;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The login keys of accounts, each read from the profile folder with the rights of the account.</summary>
/// <remarks>
/// <para>
/// The token is that of a logon without a password, which is used for the reading only. An account without a profile
/// folder has no keys. A refusal is recorded in the audit trail with its reason. Readers are bounded in number and in
/// time. Keys are not changed through this store yet.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsKeyReader(
	ISshAccountProvider accounts,
	SshOperatingSystemAccountOptions options,
	ISshAuditRecorder? audit,
	TimeProvider time) : ISshAuthorizedKeyStore, IDisposable
{
	private const string REASON = "reason";

	private readonly SemaphoreSlim _readers = new(Math.Max(1, options.MaximumKeyReaders));

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a file is refused or the keys cannot be read in time.</exception>
	public async ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		using CancellationTokenSource late = new(options.KeyReadTimeout, time);
		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);

		try
		{
			SshAccount? account = await accounts.FindAsync(userName, bound.Token).ConfigureAwait(false);

			// An administrator that is not named does not log in, so nothing of it is read.
			if (account is null
				|| (SshWindowsAccountPolicy.IsAdministrator(account)
					&& !options.PrivilegedAccounts.Contains(account.Name, StringComparer.OrdinalIgnoreCase)))
			{
				return [];
			}

			await _readers.WaitAsync(bound.Token).ConfigureAwait(false);
			// The slot is held until the reading ends, whether or not anybody still waits for it.
			Task<IReadOnlyList<SshAuthorizedKey>> reading = Task.Run(
				() =>
				{
					try
					{
						return ReadAsync(account, userName).GetAwaiter().GetResult();
					}
					finally
					{
						_ = _readers.Release();
					}
				},
				CancellationToken.None);

			return await reading.WaitAsync(bound.Token).ConfigureAwait(false);
		}
		catch (SshKeyException exception)
		{
			await RecordAsync(userName, exception.Message, cancellationToken).ConfigureAwait(false);

			throw;
		}
		catch (Exception exception) when (
			exception is IOException or UnauthorizedAccessException or ArgumentException
			|| (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			string reason = late.IsCancellationRequested ? "The work on the login keys took too long."
				: $"The login keys could not be read: {exception.Message}";
			await RecordAsync(userName, reason, cancellationToken).ConfigureAwait(false);

			throw new SshKeyException(reason, exception);
		}
	}

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: keys are only read.</exception>
	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The login keys of a Windows account are not changed through this server yet.");

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: keys are only read.</exception>
	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The login keys of a Windows account are not changed through this server yet.");

	public void Dispose() => _readers.Dispose();

	/// <summary>Gets the profile folder of the account a token is of.</summary>
	/// <param name="token">The token, open for query.</param>
	/// <returns>The folder, or <see langword="null"/> for an account that has none.</returns>
	/// <exception cref="IOException">Thrown when the system cannot say.</exception>
	internal static string? ProfileFolder(SafeAccessTokenHandle token)
	{
		int length = 0;
		_ = GetUserProfileDirectory(token, directory: null, ref length);
		int error = Marshal.GetLastPInvokeError();

		if (error == ERROR_FILE_NOT_FOUND)
		{
			return null;
		}

		if (length <= 0)
		{
			throw Failed("GetUserProfileDirectory", error);
		}

		char[] directory = new char[length];

		return GetUserProfileDirectory(token, directory, ref length)
			? new string(directory).TrimEnd('\0')
			: throw Failed("GetUserProfileDirectory", Marshal.GetLastPInvokeError());
	}

	// Blocks: the logon and the files.
	private static async Task<IReadOnlyList<SshAuthorizedKey>> ReadAsync(SshAccount account, string userName)
	{
		using SshWindowsLogon logon = SshWindowsTokens.LogOnWithoutPassword(account);

		if (ProfileFolder(logon.Token) is not { } profile)
		{
			return [];
		}

		SshWindowsKeyFileAccess files = new(
			new SecurityIdentifier(account.Id), profile, SshHomeAuthorizedKeysStore.MAXIMUM_FILE_SIZE, logon.Token);
		SshHomeAuthorizedKeysStore store = new(_ => profile, options: null, files);

		return await store.FindAsync(userName).ConfigureAwait(false);
	}

	private async ValueTask RecordAsync(string userName, string reason, CancellationToken cancellationToken)
	{
		if (audit is null)
		{
			return;
		}

		// The login is refused whatever the recorder answers.
		_ = await audit.RecordAsync(
			new SshAuditEvent
			{
				Type = SshAuditEventTypes.AUTHORIZED_KEY,
				Time = time.GetUtcNow(),
				Outcome = SshAuditOutcome.Failure,
				UserName = userName,
				Properties = new Dictionary<string, string>(StringComparer.Ordinal) { [REASON] = reason },
			},
			cancellationToken).ConfigureAwait(false);
	}
}
