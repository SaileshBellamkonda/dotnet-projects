// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Runtime.Versioning;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Models;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The login keys of accounts, each read by a process that runs as the account.</summary>
/// <remarks>
/// <para>
/// A name without an account costs what one with an account costs as far as it can: a process of the service account
/// looks for key files below <c>/</c>, and whatever it answers is thrown away. So is a name of user id 0 that the
/// settings do not name. The time the system takes to find an account and its groups still differs. Readers are bounded
/// in number, per account too, and in time. A refusal of a file is recorded in the audit trail with its reason.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed class SshLinuxKeyReaderStore(
	ISshAccountProvider accounts,
	ISshHelperProcessLauncher launcher,
	SshOperatingSystemAccountOptions options,
	string? serverName,
	ISshAuditRecorder? audit,
	TimeProvider time) : ISshAuthorizedKeyStore, IDisposable
{
	// A folder that is there, so that a reader walks and looks as it does for an account.
	private const string NO_ACCOUNT_FOLDER = "/";
	private const string REASON = "reason";

	private static readonly IReadOnlySet<string> KeyTypes =
		new SshKeyStoreOptions().KeyTypes.Select(static type => type.Name).ToHashSet(StringComparer.Ordinal);

	private readonly SemaphoreSlim _readers = new(Math.Max(1, options.MaximumKeyReaders));
	private readonly SshKeyReaderSlots _perAccount = new(options.MaximumKeyReadersPerAccount);

	// Asked for once: a name without an account then costs one question to the system, as one with an account does.
	private SshAccount? _service;

	/// <inheritdoc />
	/// <exception cref="SshKeyException">Thrown when a file is refused or the keys cannot be read in time.</exception>
	public async ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(userName);
		using CancellationTokenSource late = new(options.KeyReadTimeout, time);
		using CancellationTokenSource bound = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, late.Token);

		try
		{
			SshKeyReaderMessages.Reply reply = await ReadAsync(userName, bound.Token).ConfigureAwait(false);

			return reply.Refusal is null ? reply.Keys : throw new SshKeyException(reply.Refusal) { Failure = reply.Failure };
		}
		catch (SshKeyException exception)
		{
			await RecordAsync(userName, exception.Message, cancellationToken).ConfigureAwait(false);

			throw;
		}
		catch (Exception exception) when (
			exception is IOException || (exception is OperationCanceledException && !cancellationToken.IsCancellationRequested))
		{
			string reason = late.IsCancellationRequested ? "Reading the login keys took too long." : "The login keys could not be read.";
			await RecordAsync(userName, reason, cancellationToken).ConfigureAwait(false);

			throw new SshKeyException(reason, exception);
		}
	}

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: keys cannot be added yet.</exception>
	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The login keys of an operating system account cannot be changed yet.");

	/// <inheritdoc />
	/// <exception cref="NotSupportedException">Always: keys cannot be removed yet.</exception>
	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException("The login keys of an operating system account cannot be changed yet.");

	public void Dispose() => _readers.Dispose();

	private async Task<SshKeyReaderMessages.Reply> ReadAsync(string userName, CancellationToken cancellationToken)
	{
		SshAccount? account = await accounts.FindAsync(userName, cancellationToken).ConfigureAwait(false);
		bool known = account is not null && (account.Id != "0" || options.PrivilegedAccounts.Contains(account.Name, StringComparer.Ordinal));
		SshAccount reads = known ? account! : await ServiceAsync(cancellationToken).ConfigureAwait(false);
		Action leave = await _perAccount.EnterAsync(known ? "id:" + reads.Id : "name:" + userName, cancellationToken).ConfigureAwait(false);
		Task ended = Task.CompletedTask;

		try
		{
			await _readers.WaitAsync(cancellationToken).ConfigureAwait(false);

			try
			{
				// An account with user id 0 keeps the identity of the server, which has it.
				SshHelperIdentity identity = new(Number(reads.Id), [.. reads.Groups.Select(static group => Number(group.Id))]);
				ISshHelperProcess reader = await launcher
					.StartAsync(SshLinuxKeyReader.ROLE, reads.Id == "0" ? null : identity, serverName, cancellationToken)
					.ConfigureAwait(false);
				ended = reader.Exited;

				await using (reader.ConfigureAwait(false))
				{
					try
					{
						SshKeyReaderMessages.Request request = new(reads.Name, known ? reads.HomeDirectory : NO_ACCOUNT_FOLDER);
						await SshKeyReaderMessages.WriteAsync(reader.Channel, request, cancellationToken).ConfigureAwait(false);
						SshKeyReaderMessages.Reply reply =
							await SshKeyReaderMessages.ReadReplyAsync(reader.Channel, KeyTypes, cancellationToken).ConfigureAwait(false);

						return known ? reply : new SshKeyReaderMessages.Reply([], Refusal: null, SshKeyFailure.Unspecified);
					}
					catch
					{
						reader.Kill();

						throw;
					}
				}
			}
			finally
			{
				_ = _readers.Release();
			}
		}
		finally
		{
			// The account's slot is held until the process is gone; nothing waits for that here.
			_ = ended.ContinueWith(_ => leave(), CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
		}

		static uint Number(string id) => uint.Parse(id, NumberStyles.None, CultureInfo.InvariantCulture);
	}

	private async ValueTask<SshAccount> ServiceAsync(CancellationToken cancellationToken) =>
		_service ??= await accounts.FindAsync(options.ServiceAccount, cancellationToken).ConfigureAwait(false) is { Id: not "0" } found
			? found
			: throw new SshKeyException($"The service account '{options.ServiceAccount}' does not exist or is privileged.");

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
