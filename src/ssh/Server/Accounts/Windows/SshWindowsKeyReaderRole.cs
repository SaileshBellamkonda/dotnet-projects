// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;
using System.Security.Principal;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Server.Accounts.Linux;

namespace GoldBull.Ssh.Server.Accounts.Windows;

/// <summary>The work of a key process of Windows, which runs under the token of an account: read its login keys.</summary>
/// <remarks>
/// <para>
/// The server started the process under a service-for-user token of the account. It reads the two key files of the profile
/// folder the server names, through <see cref="SshWindowsKeyFileAccess"/> with its own user, answers once and ends.
/// </para>
/// <para>Specification: none (GoldBull design).</para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed class SshWindowsKeyReaderRole : ISshHelperProcessRole
{
	public const string ROLE = "login-keys";

	public string Name => ROLE;

	public async Task RunAsync(Stream channel, CancellationToken cancellationToken = default)
	{
		SshKeyReaderMessages.Request request =
			await SshKeyReaderMessages.ReadRequestAsync(channel, SshKeyReaderMessages.KeyTypes, cancellationToken).ConfigureAwait(false);
		SshKeyReaderMessages.Reply reply = await ReadAsync(request, cancellationToken).ConfigureAwait(false);

		await SshKeyReaderMessages.WriteAsync(channel, reply, cancellationToken).ConfigureAwait(false);
	}

	private static async Task<SshKeyReaderMessages.Reply> ReadAsync(SshKeyReaderMessages.Request request, CancellationToken cancellationToken)
	{
		if (request.Act != SshKeyReaderMessages.Operation.Find)
		{
			return new([], "The login keys of a Windows account are only read.", SshKeyFailure.Unspecified);
		}

		try
		{
			using WindowsIdentity identity = WindowsIdentity.GetCurrent();
			string profile = request.HomeDirectory;
			SshWindowsKeyFileAccess files = new(identity.User!, profile, SshHomeAuthorizedKeysStore.MAXIMUM_FILE_SIZE);
			SshHomeAuthorizedKeysStore store = new(_ => profile, options: null, files);

			return new(await store.FindAsync(request.Name, cancellationToken).ConfigureAwait(false), Refusal: null, SshKeyFailure.Unspecified);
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
