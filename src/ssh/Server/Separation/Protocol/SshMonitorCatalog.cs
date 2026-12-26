// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Frozen;

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>Who may send a message.</summary>
[Flags]
internal enum SshMonitorSender : byte
{
	NetworkProcess = 1,
	Monitor = 2,
	Both = NetworkProcess | Monitor,
}

/// <summary>What the protocol knows of one message type.</summary>
/// <param name="Sender">Who may send it.</param>
/// <param name="MaximumBody">The longest body in bytes.</param>
/// <param name="Create">Makes an empty message to read into.</param>
internal sealed record SshMonitorKind(SshMonitorSender Sender, int MaximumBody, Func<SshMonitorMessage> Create);

/// <summary>The table of every message type.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal static class SshMonitorCatalog
{
	// The length before a string or a list, and room for the small fixed fields of a message.
	private const int LENGTH = sizeof(uint);
	private const int FIXED = 64;

	private const int ATTRIBUTES = FIXED * 2 + (LENGTH + SshMonitorMaximum.USER) * 2 + LENGTH + SshMonitorMaximum.HOST
		+ LENGTH + SshMonitorMaximum.PATH + LENGTH + SshMonitorMaximum.ACCESS_LIST
		+ LENGTH + SshMonitorMaximum.EXTENDED * (LENGTH + SshMonitorMaximum.HOST + LENGTH + SshMonitorMaximum.EXTENDED_VALUE);

	private const int KEY = LENGTH + SshMonitorMaximum.KEY_BLOB;

	private const int KEY_OPTIONS = LENGTH
		+ SshMonitorMaximum.KEY_OPTIONS * (LENGTH + SshMonitorMaximum.HOST + LENGTH + SshMonitorMaximum.OPTION_VALUE + 1);

	private const int PROOF = FIXED + KEY + LENGTH + SshMonitorMaximum.SIGNATURE;

	private static readonly FrozenDictionary<SshMonitorMessageType, SshMonitorKind> s_kinds = new Dictionary<SshMonitorMessageType, SshMonitorKind>
	{
		[SshMonitorMessageType.Hello] = Request(FIXED + SshMonitorMaximum.TEXT + SshMonitorMaximum.MANIFEST, static () => new SshMonitorHello()),
		[SshMonitorMessageType.KexInit] = Request(0, static () => new SshMonitorKexInit()),
		[SshMonitorMessageType.KexStart] = Request(FIXED + SshMonitorMaximum.IDENTIFICATION + SshMonitorMaximum.KEX, static () => new SshMonitorKexStart()),
		[SshMonitorMessageType.KexMessage] = Request(LENGTH + SshMonitorMaximum.KEX, static () => new SshMonitorKexMessage()),
		[SshMonitorMessageType.AuthBegin] = Request(FIXED + SshMonitorMaximum.USER + SshMonitorMaximum.NAME, static () => new SshMonitorAuthBegin()),
		[SshMonitorMessageType.AuthKeyQuery] = Request(FIXED + SshMonitorMaximum.NAME + KEY, static () => new SshMonitorAuthKeyQuery()),
		[SshMonitorMessageType.AuthPublicKey] = Request(FIXED + SshMonitorMaximum.NAME + PROOF, static () => new SshMonitorAuthPublicKey()),
		[SshMonitorMessageType.AuthHostBased] = Request(FIXED + SshMonitorMaximum.NAME + PROOF + SshMonitorMaximum.HOST + SshMonitorMaximum.USER, static () => new SshMonitorAuthHostBased()),
		[SshMonitorMessageType.AuthPassword] = Request(FIXED + SshMonitorMaximum.PASSWORD * 2, static () => new SshMonitorAuthPassword()),
		[SshMonitorMessageType.AuthInteractive] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.TEXT, static () => new SshMonitorAuthInteractive()),
		[SshMonitorMessageType.AuthInteractiveAnswer] = Request(FIXED + SshMonitorMaximum.ROUND, static () => new SshMonitorAuthInteractiveAnswer()),
		[SshMonitorMessageType.AuthGss] = Request(FIXED + SshMonitorMaximum.TOKEN, static () => new SshMonitorAuthGss()),
		[SshMonitorMessageType.AuthCustom] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.FIELDS, static () => new SshMonitorAuthCustom()),
		[SshMonitorMessageType.OpenSession] = Request(0, static () => new SshMonitorOpenSession()),
		[SshMonitorMessageType.OpenConnect] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.PATH + SshMonitorMaximum.HOST, static () => new SshMonitorOpenConnect()),
		[SshMonitorMessageType.Listen] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.PATH, static () => new SshMonitorListen()),
		[SshMonitorMessageType.CancelListen] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.PATH, static () => new SshMonitorCancelListen()),
		[SshMonitorMessageType.SessionRequest] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.REQUEST_DATA, static () => new SshMonitorSessionRequest()),
		[SshMonitorMessageType.Sftp] = Request(FIXED + Math.Max(SshMonitorMaximum.DATA, ATTRIBUTES + LENGTH + SshMonitorMaximum.PATH), static () => new SshMonitorSftp()),
		[SshMonitorMessageType.AgentForward] = Request(FIXED, static () => new SshMonitorAgentForward()),
		[SshMonitorMessageType.X11Forward] = Request(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.COOKIE, static () => new SshMonitorX11Forward()),
		[SshMonitorMessageType.ResumableOpen] = Request(FIXED, static () => new SshMonitorResumableOpen()),
		[SshMonitorMessageType.Attach] = Request(FIXED + (SshMonitorMaximum.CANDIDATES + 1) * (LENGTH + SshMonitorMaximum.SECRET), static () => new SshMonitorAttach()),
		[SshMonitorMessageType.TransportLost] = Request(0, static () => new SshMonitorTransportLost()),
		[SshMonitorMessageType.KeyList] = Request(0, static () => new SshMonitorKeyList()),
		[SshMonitorMessageType.KeyAdd] = Request(FIXED + KEY + KEY_OPTIONS, static () => new SshMonitorKeyAdd()),
		[SshMonitorMessageType.KeyRemove] = Request(KEY, static () => new SshMonitorKeyRemove()),
		[SshMonitorMessageType.HostKeyProof] = Request(FIXED + SshMonitorMaximum.HOST_KEYS * KEY, static () => new SshMonitorHostKeyProof()),
		[SshMonitorMessageType.Report] = Request(FIXED + SshMonitorMaximum.REPORT_FIELDS * (LENGTH * 2 + SshMonitorMaximum.NAME + SshMonitorMaximum.REPORT_VALUE), static () => new SshMonitorReport()),
		[SshMonitorMessageType.Authorize] = Request(FIXED + SshMonitorMaximum.NAME * 2 + SshMonitorMaximum.REQUEST_DATA, static () => new SshMonitorAuthorize()),

		[SshMonitorMessageType.Welcome] = Reply(LENGTH + SshMonitorMaximum.IDENTIFICATION, static () => new SshMonitorWelcome()),
		[SshMonitorMessageType.Settings] = Reply(FIXED * 8 + SshMonitorMaximum.ROUND + SshMonitorMaximum.HOST * 2 + SshMonitorMaximum.HOST_KEYS * KEY, static () => new SshMonitorSettings()),
		[SshMonitorMessageType.Done] = Reply(0, static () => new SshMonitorDone()),
		[SshMonitorMessageType.Refused] = Reply(FIXED + SshMonitorMaximum.TEXT, static () => new SshMonitorRefused()),
		[SshMonitorMessageType.KexInitReply] = Reply(LENGTH + SshMonitorMaximum.KEX, static () => new SshMonitorKexInitReply()),
		[SshMonitorMessageType.KexSend] = Reply(LENGTH + SshMonitorMaximum.KEX, static () => new SshMonitorKexSend()),
		[SshMonitorMessageType.KexDone] = Reply(FIXED + SshMonitorMaximum.KEX + SshMonitorMaximum.KEY_BLOB + SshMonitorMaximum.SIGNATURE, static () => new SshMonitorKexDone()),
		[SshMonitorMessageType.AuthResult] = Reply(FIXED + SshMonitorMaximum.METHODS * (LENGTH + SshMonitorMaximum.NAME) + SshMonitorMaximum.USER + SshMonitorMaximum.ROUND, static () => new SshMonitorAuthResult()),
		[SshMonitorMessageType.AuthPrompt] = Reply(FIXED + SshMonitorMaximum.ROUND, static () => new SshMonitorAuthPrompt()),
		[SshMonitorMessageType.AuthContinue] = Reply(FIXED + SshMonitorMaximum.TOKEN, static () => new SshMonitorAuthContinue()),
		[SshMonitorMessageType.Opened] = Reply(FIXED, static () => new SshMonitorOpened()),
		[SshMonitorMessageType.Listening] = Reply(FIXED + SshMonitorMaximum.PATH, static () => new SshMonitorListening()),
		[SshMonitorMessageType.Incoming] = Reply(FIXED + SshMonitorMaximum.PATH + SshMonitorMaximum.HOST, static () => new SshMonitorIncoming()),
		[SshMonitorMessageType.SessionExit] = Reply(FIXED + SshMonitorMaximum.NAME + SshMonitorMaximum.TEXT, static () => new SshMonitorSessionExit()),
		[SshMonitorMessageType.SftpResult] = Reply(FIXED * 2 + SshMonitorMaximum.TEXT + SshMonitorMaximum.DATA + SshMonitorMaximum.DIRECTORY_BATCH, static () => new SshMonitorSftpResult()),
		[SshMonitorMessageType.Endpoint] = Reply(LENGTH + SshMonitorMaximum.PATH, static () => new SshMonitorEndpoint()),
		[SshMonitorMessageType.Resumable] = Reply(LENGTH + SshMonitorMaximum.SECRET, static () => new SshMonitorResumable()),
		[SshMonitorMessageType.Attached] = Reply(FIXED, static () => new SshMonitorAttached()),
		[SshMonitorMessageType.KeyEntry] = Reply(KEY + KEY_OPTIONS, static () => new SshMonitorKeyEntry()),
		[SshMonitorMessageType.HostKeyProofReply] = Reply(LENGTH + SshMonitorMaximum.HOST_KEYS * (LENGTH + SshMonitorMaximum.SIGNATURE), static () => new SshMonitorHostKeyProofReply()),

		[SshMonitorMessageType.Data] = Any(FIXED + SshMonitorMaximum.DATA, static () => new SshMonitorData()),
		[SshMonitorMessageType.Credit] = Any(FIXED, static () => new SshMonitorCredit()),
		[SshMonitorMessageType.Close] = Any(FIXED, static () => new SshMonitorClose()),
		[SshMonitorMessageType.Disconnect] = Any(FIXED + SshMonitorMaximum.TEXT, static () => new SshMonitorDisconnect()),
	}.ToFrozenDictionary();

	/// <summary>Looks a type up.</summary>
	/// <param name="type">The type, which may be a value without a name.</param>
	/// <returns>What is known of it, or <see langword="null"/> for an unknown type.</returns>
	public static SshMonitorKind? Find(SshMonitorMessageType type) => s_kinds.GetValueOrDefault(type);

	private static SshMonitorKind Request(int maximum, Func<SshMonitorMessage> create) => new(SshMonitorSender.NetworkProcess, maximum, create);

	private static SshMonitorKind Reply(int maximum, Func<SshMonitorMessage> create) => new(SshMonitorSender.Monitor, maximum, create);

	private static SshMonitorKind Any(int maximum, Func<SshMonitorMessage> create) => new(SshMonitorSender.Both, maximum, create);
}
