// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

using GoldBull.Ssh.Protocol.Connection;
using GoldBull.Ssh.TestKit;
using GoldBull.Ssh.Tunnels;
using GoldBull.Ssh.Tunnels.Tcp;

namespace GoldBull.Ssh.Fuzz;

/// <summary>
/// The connection protocol (RFC 4254): mutated messages are sent by one end of a real connection to the other, in
/// both directions, and the payloads of the requests and of forwarding are read on their own.
/// </summary>
/// <remarks>
/// An input is a sequence of messages, each a 16-bit length, its number and its fields, so that a mutation reaches a
/// channel that the messages before it have opened. The end that receives them answers or ends the connection for a
/// violation; an exception it does not document would be the cause of that end.
/// </remarks>
public sealed class ConnectionFuzzTests
{
	private static readonly string[] HandledRequests = ["pty-req", "env", "exec", "shell", "subsystem", "window-change", "signal", "exit-status", "exit-signal", "break"];

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Messages(bool toServer)
	{
		// How often a request reached a handler, to show that the messages get past the channel open.
		StrongBox<int> served = new();

		await Fuzzer.RunAsync(
			Sequences(),
			async (input, token) =>
			{
				await using PeerSshServer peer = new();
				peer.ChannelHandlers.Add(new Session());

				foreach (string name in HandledRequests)
				{
					peer.ChannelRequestHandlers.Add(new Requests(name, served));
				}

				(SshConnection client, SshConnection server) = await peer.CreatePairAsync(token);
				(SshConnection sender, SshConnection receiver) = toServer ? (client, server) : (server, client);

				for (int at = 0; at + 2 <= input.Length;)
				{
					int length = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(input.AsSpan(at)), input.Length - at - 2);
					at += 2;

					if (length > 0)
					{
						lock (sender.Gate)
						{
							sender.Post(input[at], input[(at + 1)..(at + length)]);
						}
					}

					at += length;
				}

				try
				{
					// The answer comes only after the other end has worked through everything before the request.
					await sender.SendGlobalRequestAsync(new SshRequest("fuzz@goldbull.test", ReadOnlyMemory<byte>.Empty, true), token);
				}
				catch (SshException)
				{
					await CheckEndAsync(receiver, token);
				}
			},
			1_500);

		if (toServer)
		{
			Assert.NotEqual(0, served.Value);
		}
	}

	[Fact]
	public async Task RequestsOfASession()
	{
		byte[] terminal = SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0) }).Data.ToArray();
		byte[] variable = SshSessionRequests.EnvironmentVariable("LANG", "C").Data.ToArray();
		byte[] command = Seeds.Fields(static (ref writer) => writer.WriteString("uptime"));
		byte[] size = Seeds.Fields(static (ref writer) =>
		{
			writer.WriteUInt32(80);
			writer.WriteUInt32(24);
			writer.WriteUInt32(0);
			writer.WriteUInt32(0);
		});
		byte[] exitSignal = Seeds.Fields(static (ref writer) =>
		{
			writer.WriteString("TERM");
			writer.WriteBoolean(true);
			writer.WriteString("ended");
			writer.WriteString("en");
		});
		byte[] flowControl = [1];
		byte[] breakLength = [0, 0, 3, 232];

		// The fuzzed reader swallows refusals, so each seed is read here by the parser it is meant for.
		SshSessionRequests.ParsePseudoTerminal(new SshRequest("pty-req", terminal, false));
		SshSessionRequests.ParseEnvironmentVariable(new SshRequest("env", variable, false));
		SshSessionRequests.ParseCommand(new SshRequest("exec", command, false));
		SshSessionRequests.ParseWindowChange(new SshRequest("window-change", size, false));
		SshSessionRequests.ParseExit(new SshRequest("exit-signal", exitSignal, false));
		SshSessionRequests.ParseFlowControl(new SshRequest("xon-xoff", flowControl, false));
		SshSessionRequests.ParseBreak(new SshRequest("break", breakLength, false));

		await Fuzzer.RunAsync(
			[terminal, variable, command, size, exitSignal, flowControl, breakLength],
			static input => ReadEveryRequest(input),
			20_000,
			typeof(SshException));
	}

	[Fact]
	public Task ForwardingPayloads()
	{
		SshTcpForwardingProtocol protocol = new();
		SshForwardingEndpoint endpoint = new("host.example", 8022);

		SshForwardingEndpoint anyPort = new("host.example", 0);
		byte[] open = Seeds.Fields(static (ref writer) =>
		{
			writer.WriteString("host.example");
			writer.WriteUInt32(22);
			writer.WriteString("127.0.0.1");
			writer.WriteUInt32(50000);
		});
		byte[] binding = protocol.EncodeBinding(endpoint).ToArray();
		byte[] reply = [0, 0, 31, 86];

		// The fuzzed readers swallow refusals, so each seed is read here by the one it is meant for.
		protocol.DecodeChannelOpen(open);
		protocol.DecodeBinding(binding);
		protocol.DecodeListenReply(anyPort, reply);

		return Fuzzer.RunAsync(
			[open, binding, reply],
			input =>
			{
				Read(() => protocol.DecodeChannelOpen(input));
				Read(() => protocol.DecodeBinding(input));
				Read(() => protocol.DecodeListenReply(anyPort, input));
			},
			20_000);

		static void Read(Action decode)
		{
			try
			{
				decode();
			}
			catch (SshException)
			{
				// A refusal; each of the three reads its own layout of the same bytes.
			}
		}
	}

	// Each parser takes the request by its name, and refuses with an SshException what is not one.
	private static void ReadEveryRequest(byte[] data)
	{
		(string Name, Action<SshRequest> Parse)[] requests =
		[
			("pty-req", static request => SshSessionRequests.ParsePseudoTerminal(request)),
			("env", static request => SshSessionRequests.ParseEnvironmentVariable(request)),
			("exec", static request => SshSessionRequests.ParseCommand(request)),
			("subsystem", static request => SshSessionRequests.ParseSubsystem(request)),
			("window-change", static request => SshSessionRequests.ParseWindowChange(request)),
			("xon-xoff", static request => SshSessionRequests.ParseFlowControl(request)),
			("signal", static request => SshSessionRequests.ParseSignal(request)),
			("exit-status", static request => SshSessionRequests.ParseExit(request)),
			("exit-signal", static request => SshSessionRequests.ParseExit(request)),
			("break", static request => SshSessionRequests.ParseBreak(request)),
		];

		foreach ((string name, Action<SshRequest> parse) in requests)
		{
			try
			{
				parse(new SshRequest(name, data, false));
			}
			catch (SshException)
			{
				// A refusal.
			}
		}
	}

	private static async Task CheckEndAsync(SshConnection connection, CancellationToken cancellationToken)
	{
		await connection.Closed.WaitAsync(cancellationToken);

		try
		{
			await connection.SendGlobalRequestAsync(new SshRequest("after@goldbull.test", ReadOnlyMemory<byte>.Empty, true), cancellationToken);
		}
		catch (SshDisconnectedException end)
		{
			// A refusal of a message is the only thing that may have ended the connection.
			for (Exception? cause = end; cause is not null; cause = cause.InnerException)
			{
				if (cause is not (SshException or IOException))
				{
					throw new InvalidOperationException("The connection failed on an unexpected exception.", cause);
				}
			}
		}
	}

	// Message numbers: RFC 4250 section 4.1.2. A side numbers its channels from 0.
	private static List<byte[]> Sequences()
	{
		byte[] open = Message(90, static (ref writer) =>
		{
			writer.WriteString("session");
			writer.WriteUInt32(0);
			writer.WriteUInt32(65536);
			writer.WriteUInt32(32768);
		});
		List<byte[]> requests =
		[
			Request("pty-req", SshSessionRequests.PseudoTerminal(new SshTerminalRequest { Type = "xterm", Size = new SshTerminalSize(80, 24, 0, 0) }).Data),
			Request("env", SshSessionRequests.EnvironmentVariable("LANG", "C").Data),
			Request("exec", Seeds.Fields(static (ref writer) => writer.WriteString("uptime"))),
			Request("window-change", new byte[16]),
			Request("signal", Seeds.Fields(static (ref writer) => writer.WriteString("INT"))),
			Request("exit-status", new byte[4]),
		];
		byte[] data = Message(94, static (ref writer) =>
		{
			writer.WriteUInt32(0);
			writer.WriteString("data");
		});
		byte[] extended = Message(95, static (ref writer) =>
		{
			writer.WriteUInt32(0);
			writer.WriteUInt32(1);
			writer.WriteString("error");
		});
		byte[] adjust = Message(93, static (ref writer) =>
		{
			writer.WriteUInt32(0);
			writer.WriteUInt32(1000);
		});
		byte[] end = Seeds.Join(OfChannel(96), OfChannel(97));

		return
		[
			Seeds.Join([open, .. requests, data, extended, adjust, end]),
			Seeds.Join(open, OfChannel(99), OfChannel(100), OfChannel(91), OfChannel(92)),
			Seeds.Join(
				Message(80, static (ref writer) =>
				{
					writer.WriteString("tcpip-forward");
					writer.WriteBoolean(true);
					writer.WriteString("localhost");
					writer.WriteUInt32(8022);
				}),
				OfChannel(81),
				OfChannel(82),
				Message(90, static (ref writer) =>
				{
					writer.WriteString("direct-tcpip");
					writer.WriteUInt32(1);
					writer.WriteUInt32(65536);
					writer.WriteUInt32(32768);
					writer.WriteString("host.example");
					writer.WriteUInt32(22);
					writer.WriteString("127.0.0.1");
					writer.WriteUInt32(50000);
				})),
		];

		static byte[] Request(string name, ReadOnlyMemory<byte> payload) => Message(98, (ref writer) =>
		{
			writer.WriteUInt32(0);
			writer.WriteString(name);
			writer.WriteBoolean(false);
		}, payload);

		static byte[] OfChannel(byte number) => Message(number, static (ref writer) => writer.WriteUInt32(0));
	}

	private static byte[] Message(byte number, Seeds.Writing fields, ReadOnlyMemory<byte> rest = default)
	{
		byte[] message = Seeds.Join([number], Seeds.Fields(fields), rest.ToArray());

		return Seeds.Join([(byte)(message.Length >> 8), (byte)message.Length], message);
	}

	private sealed class Session : ISshChannelHandler
	{
		public string ChannelType => "session";

		public async ValueTask HandleAsync(ISshChannelOpenRequest request, CancellationToken cancellationToken = default)
		{
			await using ISshChannel channel = await request.AcceptAsync(cancellationToken: cancellationToken);
			await channel.Stream.CopyToAsync(Stream.Null, cancellationToken);
		}
	}

	private sealed class Requests(string name, StrongBox<int> served) : ISshChannelRequestHandler
	{
		public string ChannelType => "session";

		public string RequestName => name;

		public ValueTask<bool> HandleAsync(ISshChannel channel, SshRequest request, CancellationToken cancellationToken = default)
		{
			Interlocked.Increment(ref served.Value);
			ReadEveryRequest(request.Data.ToArray());

			return ValueTask.FromResult(true);
		}
	}
}
