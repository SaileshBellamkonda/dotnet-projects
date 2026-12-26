// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

using GoldBull.Ssh.Keys;
using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Server.Accounts.Linux;

/// <summary>The work of a key reader process, which runs as an account: read the login keys of it.</summary>
/// <remarks>
/// <para>
/// The process took the identity of the account before this runs. It resolves the home folder with realpath(3) and
/// reads the two key files of it through <see cref="SshLinuxKeyFileAccess"/>. It answers once and ends.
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
		SshKeyReaderMessages.Request request = await SshKeyReaderMessages.ReadRequestAsync(channel, cancellationToken).ConfigureAwait(false);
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
				return new([], Refusal: null, SshKeyFailure.Unspecified);
			}

			SshHomeAuthorizedKeysStore store = new(_ => home, options: null, new SshLinuxKeyFileAccess(EffectiveUser()));

			return new(await store.FindAsync(request.Name, cancellationToken).ConfigureAwait(false), Refusal: null, SshKeyFailure.Unspecified);
		}
		catch (SshKeyException exception)
		{
			return new([], exception.Message, exception.Failure);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return new([], exception.Message, SshKeyFailure.Unspecified);
		}
	}
}
