// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Separation.Protocol;

/// <summary>The message types: requests from 1, what the monitor sends from 64, what goes both ways from 112.</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
internal enum SshMonitorMessageType : byte
{
	Hello = 1,
	KexInit = 2,
	KexStart = 3,
	KexMessage = 4,
	AuthBegin = 5,
	AuthKeyQuery = 6,
	AuthPublicKey = 7,
	AuthHostBased = 8,
	AuthPassword = 9,
	AuthInteractive = 10,
	AuthInteractiveAnswer = 11,
	AuthGss = 12,
	AuthCustom = 13,
	OpenSession = 14,
	OpenConnect = 15,
	Listen = 16,
	CancelListen = 17,
	SessionRequest = 18,
	Sftp = 19,
	AgentForward = 20,
	X11Forward = 21,
	ResumableOpen = 22,
	Attach = 23,
	TransportLost = 24,
	Service = 25,
	HostKeyProof = 28,
	Report = 29,
	Authorize = 30,
	GlobalReply = 31,
	Span = 32,

	Welcome = 64,
	Done = 65,
	Refused = 66,
	KexInitReply = 67,
	KexSend = 68,
	KexDone = 69,
	AuthResult = 70,
	AuthPrompt = 71,
	AuthContinue = 72,
	Opened = 73,
	Listening = 74,
	Incoming = 75,
	SessionExit = 76,
	SftpResult = 77,
	Endpoint = 78,
	Resumable = 79,
	Attached = 80,
	ServiceResult = 81,
	HostKeyProofReply = 82,
	Settings = 83,
	GlobalRequest = 84,

	Data = 112,
	Credit = 113,
	Close = 114,
	Disconnect = 115,
}
