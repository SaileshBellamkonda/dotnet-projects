// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Server.Separation.Protocol;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The monitor protocol: the codec takes a message of either side or refuses it with an <see cref="SshException"/>, what it
/// takes is written back byte for byte, and the gate in front of the state machine never throws, whatever a network process
/// sends in whatever order.
/// </summary>
public sealed class MonitorFuzzTests
{
	[Fact]
	public Task MessagesOfEitherSide() => Fuzzer.RunAsync(
		[.. Requests(), .. Replies()],
		static async (input, token) =>
		{
			using MemoryStream channel = new(input);

			while (true)
			{
				long start = channel.Position;

				if (await SshMonitorCodec.ReadAsync(channel, SshMonitorSender.Both, token) is not { } message)
				{
					return;
				}

				ArrayBufferWriter<byte> again = new();
				SshMonitorCodec.Write(message, again);

				if (!again.WrittenSpan.SequenceEqual(input.AsSpan((int)start, (int)(channel.Position - start))))
				{
					throw new InvalidOperationException($"A {message.Type} message has two encodings.");
				}
			}
		},
		50_000,
		typeof(SshException));

	[Fact]
	public Task RequestsInAnyOrder() => Fuzzer.RunAsync(
		[Join(Requests())],
		static async (input, token) =>
		{
			SshMonitorStateMachine states = new(TimeProvider.System);
			SshMonitorGate gate = new(states, audit: null, guard: null, remoteEndPoint: null, static () => { });
			using MemoryStream channel = new(input);
			bool exchanging = false;

			while (await gate.ReceiveAsync(channel, token) is { } message)
			{
				// The monitor's part, so that later states are reached.
				if (message is SshMonitorKexStart)
				{
					exchanging = true;
				}
				else if (exchanging && message is SshMonitorKexMessage)
				{
					exchanging = false;
					states.CompleteKeyExchange();
				}
				else if (message is SshMonitorAuthInteractive)
				{
					states.AwaitClient();
				}
				else if (message is SshMonitorAuthPassword)
				{
					_ = states.CompleteLogin(states.UserName!);
				}
				else if (message is SshMonitorAuthHostBased or SshMonitorAuthInteractiveAnswer)
				{
					states.CompleteRequest();
				}

				message.Erase();
			}
		},
		20_000);

	private static byte[] Frame(SshMonitorMessage message)
	{
		ArrayBufferWriter<byte> output = new();
		SshMonitorCodec.Write(message, output);

		return output.WrittenSpan.ToArray();
	}

	private static byte[] Join(byte[][] frames) => [.. frames.SelectMany(static frame => frame)];

	// In an order a connection could send them in.
	private static byte[][] Requests() =>
	[
		Frame(new SshMonitorHello { ProtocolVersion = 1, Build = "1.0" }),
		Frame(new SshMonitorKexInit()),
		Frame(new SshMonitorKexStart { ClientIdentification = [1, 2], ClientInit = [20, 0] }),
		Frame(new SshMonitorKexMessage { Payload = [30, 1] }),
		Frame(new SshMonitorAuthBegin { UserName = "anna", ServiceName = "ssh-connection" }),
		Frame(new SshMonitorAuthHostBased { Algorithm = "a", KeyBlob = [1], ClientHost = "h", ClientUser = "u", Signature = [2] }),
		Frame(new SshMonitorAuthInteractive { Language = "en" }),
		Frame(new SshMonitorAuthInteractiveAnswer { Answers = [[1], [2]] }),
		Frame(new SshMonitorAuthPassword { Password = [1, 2, 3] }),
		Frame(new SshMonitorOpenSession()),
		Frame(new SshMonitorSessionRequest { SessionId = 1, RequestName = "exec", WantReply = true, Data = [0, 0, 0, 1, 65] }),
		Frame(new SshMonitorSftp
		{
			Operation = SshMonitorSftpOperation.OpenFile,
			Path = "/a",
			Attributes = new SshMonitorAttributes
			{
				Fields = SshMonitorAttributeFields.Size | SshMonitorAttributeFields.Owner,
				Size = 1,
				Owner = "o",
				Extended = [new SshMonitorExtendedAttribute { Name = "a@b", Value = [1] }],
			},
		}),
		Frame(new SshMonitorSftp { Operation = SshMonitorSftpOperation.ReadFile, Handle = 1, Offset = 2, Length = 3 }),
		Frame(new SshMonitorAttach { Secrets = [new byte[32]], ClientRead = 1 }),
		Frame(new SshMonitorKeyAdd { KeyBlob = [1], Options = [new SshMonitorKeyOption { Name = "o", Value = [1], Critical = true }] }),
		Frame(new SshMonitorHostKeyProof { Form = 1, Keys = [[1]] }),
		Frame(new SshMonitorReport { Fields = [new SshMonitorField { Name = "a", Value = "1" }, new SshMonitorField { Name = "b" }] }),
		Frame(new SshMonitorData { StreamId = 1, Data = [1] }),
		Frame(new SshMonitorDisconnect { Reason = 11, Description = "bye" }),
	];

	private static byte[][] Replies() =>
	[
		Frame(new SshMonitorKexDone { SharedSecret = [1], ExchangeHash = [2], HostKeyBlob = [3], HostKeySignature = [4] }),
		Frame(new SshMonitorAuthResult { Outcome = SshMonitorAuthOutcome.PartialSuccess, Methods = ["publickey", "password"] }),
		Frame(new SshMonitorAuthPrompt { Name = "n", Prompts = [new SshMonitorPrompt { Text = "p", Echo = true }] }),
		Frame(new SshMonitorSftpResult { Entries = [new SshMonitorEntry { Name = "f" }], Space = new SshMonitorSpace { Known = 1 } }),
	];
}
