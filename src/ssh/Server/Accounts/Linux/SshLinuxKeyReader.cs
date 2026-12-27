// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The work of a key process, which runs as an account: read or change the login keys of it.</summary>
/// <remarks>
/// <para>
/// The process took the identity of the account before this runs. It resolves the home folder with realpath(3) and
/// reads the two key files of it through <see cref="SshLinuxKeyFileAccess"/>, or changes them through
/// <see cref="SshLinuxKeyWriter"/>. It answers once and ends.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("linux")]
internal sealed partial class SshLinuxKeyReader : ISshHelperProcessRole
{
	public const string ROLE = "login-keys";

	public string Name => ROLE;

	public async Task RunAsync(Stream channel, CancellationToken cancellationToken = default)
	{
		SshKeyReaderMessages.Request request =
			await SshKeyReaderMessages.ReadRequestAsync(channel, SshLinuxKeyReaderStore.KeyTypes, cancellationToken).ConfigureAwait(false);
		SshKeyReaderMessages.Reply reply = await ReadAsync(request, cancellationToken).ConfigureAwait(false);

		await SshKeyReaderMessages.WriteAsync(channel, reply, cancellationToken).ConfigureAwait(false);
	}

	[LibraryImport("libc", EntryPoint = "geteuid")]
	[DefaultDllImportSearchPaths(DllImportSearchPath.SafeDirectories)]
	private static partial uint EffectiveUser();

	private static async Task<SshKeyReaderMessages.Reply> ReadAsync(SshKeyReaderMessages.Request request, CancellationToken cancellationToken)
	{
		try
		{
			if (SshLinuxKeyFileAccess.Resolve(request.HomeDirectory) is not { } home)
			{
				return request.Act == SshKeyReaderMessages.Operation.Add
					? new([], "The user has no home folder.", SshKeyFailure.Unspecified)
					: new([], Refusal: null, SshKeyFailure.Unspecified);
			}

			if (request.Act == SshKeyReaderMessages.Operation.Find)
			{
				SshHomeAuthorizedKeysStore reads = new(_ => home, options: null, new SshLinuxKeyFileAccess(EffectiveUser()));

				return new(await reads.FindAsync(request.Name, cancellationToken).ConfigureAwait(false), Refusal: null, SshKeyFailure.Unspecified);
			}

			if (request.Key is not { } key)
			{
				return new([], "A change names no key.", SshKeyFailure.Unspecified);
			}

			SshLinuxKeyWriter.RestrictNewFiles();
			SshHomeAuthorizedKeysStore store = new(_ => home, options: null, new SshLinuxKeyWriter(EffectiveUser(), home));

			if (request.Act == SshKeyReaderMessages.Operation.Add)
			{
				await store.AddAsync(request.Name, key, cancellationToken).ConfigureAwait(false);

				return new([], Refusal: null, SshKeyFailure.Unspecified);
			}

			bool removed = await store.RemoveAsync(request.Name, key.Key, cancellationToken).ConfigureAwait(false);

			return new([], Refusal: null, SshKeyFailure.Unspecified, removed);
		}
		catch (SshKeyException exception)
		{
			return new([], exception.Message, exception.Failure);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
		{
			return new([], exception.Message, SshKeyFailure.Unspecified);
		}
	}
}
