// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

public sealed partial class DialogLoginFlowTests
{
	#region Questions

	/// <summary>
	/// Verifies that a question of the description is answered once, with the Enter key of the transport after the answer, wherever it comes in the exchange, and that the login still ends at the prompt.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AnswersAQuestionOfTheDescriptionOnce()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			return line switch
			{
				"netops" => [new ScriptChunk("Password: ")],
				TestSessions.PASSWORD => [new ScriptChunk("\r\nYour password has expired. Change it now? [Y/N]: ")],
				"N" => Done(),
				_ => [],
			};

			IReadOnlyList<ScriptChunk> Done()
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nrouter#")];
			}
		};
		PlatformDescriptor lab = Lab(new DialogLoginSpec { Questions = [new StartupQuestion { Pattern = @"Change it now\? \[Y/N\]:[ \t]*\z", Answer = "N" }] });

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, lab), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "N\n"], transport.Writes.Take(3));
		Assert.Equal(1, transport.Writes.Count(static write => write.StartsWith('N')));
	}

	/// <summary>
	/// Verifies that a question that ends in the words of a prompt for the password is taken for the question, and not for a device that asks for the credentials again.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AQuestionThatEndsLikeAPasswordPrompt_IsAnsweredAndNotTakenForARepeatedLogin()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = TestSessions.NewTransport(time, prompt: "router#");
		transport.Emit("Username: ");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (line == "netops")
			{
				return [new ScriptChunk("Password: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				return [new ScriptChunk("\r\nSelect a password rule (Enter keeps it):")];
			}

			if (line == "N")
			{
				loggedIn = true;
				return [new ScriptChunk("\r\nrouter#")];
			}

			return [];
		};
		PlatformDescriptor lab = Lab(new DialogLoginSpec { Questions = [new StartupQuestion { Pattern = @"Select a password rule[^\r\n]*:[ \t]*\z", Answer = "N" }] });

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(time, lab), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "N\n"], transport.Writes.Take(3));
	}

	/// <summary>
	/// Verifies that a question of the platform (the setup dialog of a router that was never configured) is answered during the login as well, before the prompt for the user name.
	/// </summary>
	[Fact]
	public async Task DialogLogin_AnswersAStartupQuestionOfThePlatform()
	{
		// Arrange
		ManualTimeProvider time = new();
		ScriptedDeviceTransport transport = LoginDevice(time, greeting: "Would you like to enter the initial configuration dialog? [yes/no]: ");
		transport.Responder = write =>
		{
			string line = write.TrimEnd('\r', '\n');
			return line switch
			{
				"no" => [new ScriptChunk("\r\nUsername: ")],
				"netops" => [new ScriptChunk("Password: ")],
				TestSessions.PASSWORD => [new ScriptChunk("\r\nrouter#")],
				_ => null,
			};
		};

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", time, protocol: TransportDescriptor.ForTelnetLike()));

		// Assert
		Assert.Equal(["no\n", "netops\r", TestSessions.PASSWORD + "\r"], transport.Writes.Take(3));
	}

	#endregion
}
