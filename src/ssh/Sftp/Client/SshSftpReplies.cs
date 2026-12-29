// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Sftp.Client;

/// <summary>Turns the replies of a server into what a caller gets.</summary>
/// <remarks>
/// <para>
/// Specification: draft-ietf-secsh-filexfer-02 section 7.
/// </para>
/// </remarks>
internal static class SshSftpReplies
{
	private const int LONGEST_TEXT = 256;

	/// <summary>Gets the value a request asked for, or throws what the status says.</summary>
	public static async ValueTask<TReply> ValueAsync<TReply>(SshSftpPendingRequest pending)
		where TReply : SshSftpIdentifiedMessage
	{
		SshSftpIdentifiedMessage reply = await pending.Reply.ConfigureAwait(false);

		return reply as TReply ?? throw Failed((SshSftpStatusMessage)reply);
	}

	/// <summary>Waits for the status of a request and throws unless it says that it was done.</summary>
	public static async ValueTask ConfirmAsync(SshSftpPendingRequest pending)
	{
		SshSftpStatusMessage status = await ValueAsync<SshSftpStatusMessage>(pending).ConfigureAwait(false);

		if (status.Code != SshSftpStatusCode.Ok)
		{
			throw Failed(status);
		}
	}

	public static SshSftpException Failed(SshSftpStatusMessage status) =>
		new($"The server answered {status.Code}: {Shown(status.Message)}")
		{
			Status = status.Code,
			UnknownPrincipals = status.UnknownPrincipals,
		};

	// The text is the server's: without control characters, which could forge lines of a log, and not without end.
	private static string Shown(string text) => string.Create(Math.Min(text.Length, LONGEST_TEXT), text, static (shown, from) =>
	{
		for (int i = 0; i < shown.Length; i++)
		{
			shown[i] = char.IsControl(from[i]) || from[i] is '\u2028' or '\u2029' ? ' ' : from[i];
		}
	});
}
