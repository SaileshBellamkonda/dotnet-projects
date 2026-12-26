// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Buffers.Binary;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Server.Separation;

// One message of every type with every field set to something that is not its default, and the bytes of hostile frames.
internal static class MonitorSamples
{
	public static byte[] Fill(int length, byte value = 7) => [.. Enumerable.Repeat(value, length)];

	public static byte[] Encode(SshMonitorMessage message)
	{
		ArrayBufferWriter<byte> output = new();
		SshMonitorCodec.Write(message, output);

		return output.WrittenSpan.ToArray();
	}

	public static SshMonitorMessage Decode(byte[] frame, SshMonitorSender from = SshMonitorSender.Both)
	{
		SshMonitorHeader header = SshMonitorCodec.ReadHeader(frame.AsSpan(0, SshMonitorCodec.HEADER_LENGTH), from);

		return SshMonitorCodec.Decode(header, frame.AsMemory(SshMonitorCodec.HEADER_LENGTH));
	}

	// A frame written by hand: the length need not be that of the body.
	public static byte[] Frame(SshMonitorMessageType type, byte[] body, uint? length = null)
	{
		byte[] frame = new byte[SshMonitorCodec.HEADER_LENGTH + body.Length];
		BinaryPrimitives.WriteUInt32BigEndian(frame, length ?? (uint)body.Length);
		frame[4] = (byte)type;
		BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(5), 1);
		body.CopyTo(frame, SshMonitorCodec.HEADER_LENGTH);

		return frame;
	}

	public static SshMonitorAttributes Attributes() => new()
	{
		Fields = (SshMonitorAttributeFields)((1u << 19) - 1),
		FileType = 1,
		Size = 2,
		AllocationSize = 3,
		UserId = 4,
		GroupId = 5,
		Owner = "owner",
		Group = "group",
		Permissions = 6,
		AccessTime = 7,
		CreateTime = 8,
		ModifyTime = 9,
		ChangeTime = 10,
		AttributeBits = 11,
		ValidAttributeBits = 12,
		TextHint = 13,
		MimeType = "text/plain",
		LinkCount = 14,
		UntranslatedName = [1],
		AccessList = [2],
		Extended = [new SshMonitorExtendedAttribute { Name = "a@b", Value = [3] }],
	};

	public static SshMonitorMessage Of(SshMonitorMessageType type)
	{
		SshMonitorMessage message = type switch
		{
			SshMonitorMessageType.Hello => new SshMonitorHello { ProtocolVersion = 1, Build = "1.0", Manifest = Fill(32, (byte)'a') },
			SshMonitorMessageType.KexInit => new SshMonitorKexInit(),
			SshMonitorMessageType.KexStart => new SshMonitorKexStart { ClientIdentification = [1], ClientInit = [2] },
			SshMonitorMessageType.KexMessage => new SshMonitorKexMessage { Payload = [1, 2] },
			SshMonitorMessageType.AuthBegin => new SshMonitorAuthBegin { UserName = "anna", ServiceName = "ssh-connection" },
			SshMonitorMessageType.AuthKeyQuery => new SshMonitorAuthKeyQuery { Algorithm = "rsa-sha2-256", KeyBlob = [1] },
			SshMonitorMessageType.AuthPublicKey => new SshMonitorAuthPublicKey { Algorithm = "rsa-sha2-256", KeyBlob = [1], Signature = [2] },
			SshMonitorMessageType.AuthHostBased => new SshMonitorAuthHostBased
			{
				Algorithm = "rsa-sha2-256",
				KeyBlob = [1],
				ClientHost = "host.example",
				ClientUser = "ben",
				Signature = [2],
			},
			SshMonitorMessageType.AuthPassword => new SshMonitorAuthPassword { Password = [1], Change = true, NewPassword = [2] },
			SshMonitorMessageType.AuthInteractive => new SshMonitorAuthInteractive { Language = "en", Submethods = "pam" },
			SshMonitorMessageType.AuthInteractiveAnswer => new SshMonitorAuthInteractiveAnswer { Answers = [[1], []] },
			SshMonitorMessageType.AuthGss => new SshMonitorAuthGss { Step = SshMonitorGssStep.Token, Data = [1] },
			SshMonitorMessageType.AuthCustom => new SshMonitorAuthCustom { Method = "none", Number = 60, Fields = [1] },
			SshMonitorMessageType.OpenSession => new SshMonitorOpenSession(),
			SshMonitorMessageType.OpenConnect => new SshMonitorOpenConnect
			{
				ChannelType = "direct-tcpip",
				Host = "db.example",
				Port = 1,
				OriginatorAddress = "127.0.0.1",
				OriginatorPort = 2,
			},
			SshMonitorMessageType.Listen => new SshMonitorListen { ProtocolName = "tcpip-forward", Address = "localhost", Port = 80 },
			SshMonitorMessageType.CancelListen => new SshMonitorCancelListen { ProtocolName = "tcpip-forward", Address = "localhost", Port = 80 },
			SshMonitorMessageType.SessionRequest => new SshMonitorSessionRequest { SessionId = 3, RequestName = "exec", WantReply = true, Data = [1] },
			SshMonitorMessageType.Sftp => new SshMonitorSftp { Operation = SshMonitorSftpOperation.Rename, Path = "/a", TargetPath = "/b", Flags = 1 },
			SshMonitorMessageType.AgentForward => new SshMonitorAgentForward { SessionId = 3 },
			SshMonitorMessageType.X11Forward => new SshMonitorX11Forward
			{
				SessionId = 3,
				SingleConnection = true,
				AuthenticationProtocol = "MIT-MAGIC-COOKIE-1",
				Cookie = "00ff",
				Screen = 1,
			},
			SshMonitorMessageType.ResumableOpen => new SshMonitorResumableOpen { SessionId = 3, ReplaySize = 4 },
			SshMonitorMessageType.Attach => new SshMonitorAttach { Secrets = [Fill(32)], NextSecret = Fill(32, 8), ClientRead = 9 },
			SshMonitorMessageType.TransportLost => new SshMonitorTransportLost(),
			SshMonitorMessageType.KeyList => new SshMonitorKeyList(),
			SshMonitorMessageType.KeyAdd => new SshMonitorKeyAdd
			{
				KeyBlob = [1],
				Options = [new SshMonitorKeyOption { Name = "no-pty", Value = [2], Critical = true }],
				Overwrite = true,
			},
			SshMonitorMessageType.KeyRemove => new SshMonitorKeyRemove { KeyBlob = [1] },
			SshMonitorMessageType.HostKeyProof => new SshMonitorHostKeyProof { Form = 1, Keys = [[1], [2]] },
			SshMonitorMessageType.Report => new SshMonitorReport
			{
				Event = SshMonitorReportType.Channel,
				Failed = true,
				Fields = [new SshMonitorField { Name = "reason", Value = "text" }],
			},
			SshMonitorMessageType.Authorize => new SshMonitorAuthorize
			{
				Kind = SshMonitorAuthorizeKind.ChannelRequest,
				SessionId = 2,
				ChannelType = "session",
				RequestName = "pty-req",
				Data = [1],
			},
			SshMonitorMessageType.Welcome => new SshMonitorWelcome { ServerIdentification = [1] },
			SshMonitorMessageType.Done => new SshMonitorDone(),
			SshMonitorMessageType.Refused => new SshMonitorRefused { Reason = SshMonitorRefusal.Failed, Description = "no" },
			SshMonitorMessageType.KexInitReply => new SshMonitorKexInitReply { ServerInit = [1] },
			SshMonitorMessageType.KexSend => new SshMonitorKexSend { Payload = [1] },
			SshMonitorMessageType.KexDone => new SshMonitorKexDone { SharedSecret = [1], ExchangeHash = [2], HostKeyBlob = [3], HostKeySignature = [4] },
			SshMonitorMessageType.AuthResult => new SshMonitorAuthResult
			{
				Outcome = SshMonitorAuthOutcome.Success,
				Methods = ["publickey"],
				UserName = "anna",
				Prompt = "p",
			},
			SshMonitorMessageType.AuthPrompt => new SshMonitorAuthPrompt
			{
				Name = "n",
				Instruction = "i",
				Prompts = [new SshMonitorPrompt { Text = "Code:", Echo = true }],
			},
			SshMonitorMessageType.AuthContinue => new SshMonitorAuthContinue { Number = 61, Data = [1] },
			SshMonitorMessageType.Opened => new SshMonitorOpened { Id = 4 },
			SshMonitorMessageType.Listening => new SshMonitorListening { ListenerId = 1, Address = "localhost", Port = 80 },
			SshMonitorMessageType.Incoming => new SshMonitorIncoming
			{
				ListenerId = 1,
				StreamId = 2,
				ConnectedAddress = "localhost",
				ConnectedPort = 3,
				OriginatorAddress = "::1",
				OriginatorPort = 4,
			},
			SshMonitorMessageType.SessionExit => new SshMonitorSessionExit
			{
				SessionId = 3,
				HasExitStatus = true,
				ExitStatus = 1,
				SignalName = "TERM",
				CoreDumped = true,
				ErrorMessage = "e",
			},
			SshMonitorMessageType.SftpResult => new SshMonitorSftpResult
			{
				Status = 1,
				Message = "m",
				Handle = 2,
				Data = [3],
				Entries = [new SshMonitorEntry { Name = "f", LongName = "-rw f", Attributes = Attributes() }],
				Space = new SshMonitorSpace { Known = 31, BytesOnDevice = 1, BytesPerAllocationUnit = 2 },
			},
			SshMonitorMessageType.Endpoint => new SshMonitorEndpoint { Name = "/tmp/agent" },
			SshMonitorMessageType.Resumable => new SshMonitorResumable { Secret = Fill(32) },
			SshMonitorMessageType.Attached => new SshMonitorAttached { SessionId = 3, Accepted = 4 },
			SshMonitorMessageType.KeyEntry => new SshMonitorKeyEntry { KeyBlob = [1], Options = [new SshMonitorKeyOption { Name = "o" }] },
			SshMonitorMessageType.HostKeyProofReply => new SshMonitorHostKeyProofReply { Proofs = [[1]] },
			SshMonitorMessageType.Settings => new SshMonitorSettings { ConnectionId = "1", HostKeys = [[1]], RunsShell = true },
			SshMonitorMessageType.Data => new SshMonitorData { StreamId = 5, Kind = SshMonitorDataKind.Error, Data = [1] },
			SshMonitorMessageType.Credit => new SshMonitorCredit { StreamId = 5, Bytes = 6 },
			SshMonitorMessageType.Close => new SshMonitorClose { StreamId = 5, Mode = SshMonitorCloseMode.CompleteWrites },
			SshMonitorMessageType.Disconnect => new SshMonitorDisconnect { Reason = 11, Description = "bye" },
			_ => throw new ArgumentOutOfRangeException(nameof(type), type, "There is no sample of this type."),
		};

		message.Correlation = 42;

		return message;
	}
}
