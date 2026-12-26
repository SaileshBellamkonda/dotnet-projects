// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>Which replies a request has, and which of them is its last.</summary>
/// <remarks>
/// <para>
/// A request has one reply, with three exceptions. A step of a key exchange has any number of
/// <see cref="SshMonitorMessageType.KexSend"/> and then <see cref="SshMonitorMessageType.Done"/>, when the exchange
/// waits for the client, or <see cref="SshMonitorMessageType.KexDone"/>. A step of an authentication that sends the
/// client messages of its own has any number of <see cref="SshMonitorMessageType.AuthContinue"/> and then
/// <see cref="SshMonitorMessageType.Done"/>, when it waits for the client, or an
/// <see cref="SshMonitorMessageType.AuthResult"/>. A key list has any number of
/// <see cref="SshMonitorMessageType.KeyEntry"/> and then <see cref="SshMonitorMessageType.Done"/>.
/// <see cref="SshMonitorMessageType.Refused"/> ends any request.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal static class SshMonitorReplies
{
	/// <summary>Says whether no other reply follows this one.</summary>
	/// <param name="reply">The type of a reply.</param>
	/// <returns><see langword="true"/> when the request is answered with it.</returns>
	public static bool IsLast(SshMonitorMessageType reply) =>
		reply is not (SshMonitorMessageType.KexSend or SshMonitorMessageType.AuthContinue or SshMonitorMessageType.KeyEntry);

	/// <summary>Says whether a reply is one the monitor may give to a request.</summary>
	/// <param name="request">The type of the request.</param>
	/// <param name="reply">The type of the reply.</param>
	/// <returns><see langword="true"/> when the two fit.</returns>
	public static bool Fits(SshMonitorMessageType request, SshMonitorMessageType reply) =>
		reply == SshMonitorMessageType.Refused || request switch
		{
			SshMonitorMessageType.Hello => reply == SshMonitorMessageType.Welcome,
			SshMonitorMessageType.KexInit => reply == SshMonitorMessageType.KexInitReply,
			SshMonitorMessageType.KexStart or SshMonitorMessageType.KexMessage => reply is SshMonitorMessageType.KexSend
				or SshMonitorMessageType.Done or SshMonitorMessageType.KexDone,
			SshMonitorMessageType.AuthBegin => reply == SshMonitorMessageType.Done,
			SshMonitorMessageType.AuthKeyQuery or SshMonitorMessageType.AuthPublicKey or SshMonitorMessageType.AuthHostBased
				or SshMonitorMessageType.AuthPassword or SshMonitorMessageType.AuthInteractive
				or SshMonitorMessageType.AuthInteractiveAnswer or SshMonitorMessageType.AuthGss
				or SshMonitorMessageType.AuthCustom => reply is SshMonitorMessageType.AuthResult or SshMonitorMessageType.AuthPrompt
					or SshMonitorMessageType.AuthContinue or SshMonitorMessageType.Done,
			SshMonitorMessageType.OpenSession or SshMonitorMessageType.OpenConnect => reply == SshMonitorMessageType.Opened,
			SshMonitorMessageType.Listen => reply == SshMonitorMessageType.Listening,
			// A request that makes an endpoint for a session is answered with the listener.
			SshMonitorMessageType.Authorize => reply is SshMonitorMessageType.Done or SshMonitorMessageType.Listening,
			SshMonitorMessageType.Sftp => reply == SshMonitorMessageType.SftpResult,
			SshMonitorMessageType.AgentForward or SshMonitorMessageType.X11Forward => reply == SshMonitorMessageType.Endpoint,
			SshMonitorMessageType.ResumableOpen => reply == SshMonitorMessageType.Resumable,
			SshMonitorMessageType.Attach => reply == SshMonitorMessageType.Attached,
			SshMonitorMessageType.KeyList => reply is SshMonitorMessageType.KeyEntry or SshMonitorMessageType.Done,
			SshMonitorMessageType.HostKeyProof => reply == SshMonitorMessageType.HostKeyProofReply,
			SshMonitorMessageType.CancelListen or SshMonitorMessageType.SessionRequest or SshMonitorMessageType.TransportLost
				or SshMonitorMessageType.KeyAdd or SshMonitorMessageType.KeyRemove => reply == SshMonitorMessageType.Done,
			_ => false,
		};
}
