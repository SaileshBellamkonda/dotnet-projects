// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net.Sockets;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// Tests of what a <see cref="DeviceSession"/> puts on the wire when it runs over the real Telnet transport: the core writes the Enter sequence of the platform whatever the transport is, and the transport ends the lines the way
/// the network virtual terminal does, so the two together must leave a line end that a device takes for one. The device here records the raw bytes it receives and finds line ends the way a router does (a carriage return ends a
/// line, and so does a line feed that does not directly follow a carriage return), which a scripted server that normalizes line ends would hide.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TelnetSessionWireTests
{
	private const string PROMPT = "router#";

	private const string PASSWORD = "lab-password";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	// Counts the line ends in a chunk of what the client sent: a line feed that directly follows a carriage return (also from the chunk before) belongs to it.
	private static int CountLineEnds(ReadOnlySpan<byte> chunk, ref byte previous)
	{
		int ends = 0;
		foreach (byte current in chunk)
		{
			if (previous == (byte)'\r' && current == (byte)'\n')
			{
				previous = 0;
				continue;
			}

			previous = current;
			if (current is (byte)'\r' or (byte)'\n')
			{
				ends++;
			}
		}

		return ends;
	}

	// A device that records the bytes it receives exactly as they arrived. It asks for a user name and a password first when it requires a login, echoes the password as a badly configured terminal does, and then echoes
	// every chunk the client sends and shows the prompt after every line, until the token is cancelled.
	private static async Task RecordAsync(NetworkStream server, List<byte> received, bool requiresLogin, CancellationToken stop)
	{
		byte[] buffer = new byte[1024];
		byte[] prompt = Encoding.ASCII.GetBytes(PROMPT);
		byte previous = 0;
		int loginLines = 0;
		try
		{
			await server.WriteAsync(requiresLogin ? Encoding.ASCII.GetBytes("\r\nUser Access Verification\r\n\r\nUsername: ") : prompt, stop);
			while (true)
			{
				int read = await server.ReadAsync(buffer, stop);
				if (read == 0)
				{
					return;
				}

				lock (received)
				{
					received.AddRange(buffer.AsSpan(0, read).ToArray());
				}

				int ended = CountLineEnds(buffer.AsSpan(0, read), ref previous);
				if (requiresLogin && loginLines < 2)
				{
					if (ended > 0)
					{
						loginLines += ended;
						await server.WriteAsync(Encoding.ASCII.GetBytes(loginLines == 1 ? "Password: " : PASSWORD + "\r\n\r\n" + PROMPT), stop);
					}

					continue;
				}

				await server.WriteAsync(buffer.AsMemory(0, read), stop);
				if (ended > 0)
				{
					await server.WriteAsync(prompt, stop);
				}
			}
		}
		catch (OperationCanceledException) when (stop.IsCancellationRequested)
		{
		}
		catch (IOException)
		{
			// The session closed the connection while an echo or a prompt was still on its way to it. What it sent is recorded.
		}
	}

	/// <summary>
	/// Verifies that a session that opens and runs a command over the real Telnet transport leaves a line end that the device takes for one after the login, the Enter key and the command, and that no line feed on the wire is
	/// bare. The login of the platform ends the user name with a carriage return alone, so the Enter key that follows must still be a line end of its own: a device takes a bare line feed after a carriage return for the end of
	/// the same line and the session would wait for a prompt that never comes.
	/// </summary>
	/// <param name="requiresLogin">Whether the device asks for a user name and a password before it shows its prompt.</param>
	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Session_OverTheTelnetTransport_WritesOnlyCarriageReturnLineFeedPairs(bool requiresLogin)
	{
		// Arrange
		await using LoopbackDevice device = new();
		IDeviceTransport transport = await TelnetHarness.AllowedFactory().CreateAsync(TelnetHarness.Request(device.Port), Ct);
		NetworkStream server = await device.AcceptAsync(Ct);
		List<byte> received = [];
		DeviceConnectionOptions options = new()
		{
			Host = "127.0.0.1",
			DriverRegistry = AllDrivers.Registry,
			Port = device.Port,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = PASSWORD,
			Transport = TransportDescriptor.ForTelnetLike(),
		};

		// Act
		CancellationTokenSource stop = CancellationTokenSource.CreateLinkedTokenSource(Ct);
		Task recorder = RecordAsync(server, received, requiresLogin, stop.Token);
		try
		{
			await using DeviceSession session = await DeviceSession.CreateAsync(transport, options, Ct);
			_ = await session.SendCommandAsync("show clock", cancellationToken: Ct);
		}
		finally
		{
			await stop.CancelAsync();
			await recorder;
			stop.Dispose();
		}

		// Assert
		byte[] wire;
		lock (received)
		{
			wire = [.. received];
		}

		string text = Encoding.ASCII.GetString(wire);
		Assert.Contains("show clock\r\n", text, StringComparison.Ordinal);
		Assert.DoesNotContain(Enumerable.Range(0, wire.Length), index => wire[index] == (byte)'\n' && (index == 0 || wire[index - 1] != (byte)'\r'));
	}
}
