// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the enable flow of Cisco IOS on a scripted device whose output has the shapes the anchored question exists for.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CiscoIosEnableTests
{
	private const string SECRET = "s3cret";

	private static readonly TimeSpan _questionDelay = TimeSpan.FromSeconds(2);

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a line that mentions the password and ends in a colon, before the question itself, is not taken for the question. The secret is typed once, and only after the device
	/// asked for it at the end of its output.
	/// </summary>
	[Fact]
	public async Task EnableAsync_WhenAnEarlierLineMentionsThePassword_TypesTheSecretOnlyAtTheQuestion()
	{
		// Arrange
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, "router>");
		TimeSpan? secretWrittenAt = null;
		bool privileged = false;
		transport.Responder = write =>
		{
			switch (write)
			{
				case "enable\n":
					return
					[
						new ScriptChunk("enable\r\n% Notice: change the enable password every ninety days, and type it at the prompt:\r\n"),
						new ScriptChunk("Password: ", _questionDelay),
					];
				case SECRET + "\n":
					secretWrittenAt = _time.Elapsed;
					privileged = true;
					transport.Prompt = "router#";
					return [new ScriptChunk("\r\nrouter#")];
				case "\n" when privileged:
					return [new ScriptChunk("\r\nrouter#")];
				default:
					return null;
			}
		};
		await using DeviceSession session = await TestSessions.OpenAsync("cisco_ios", transport, _time);
		TimeSpan askedAt = _time.Elapsed;

		// Act
		_ = await session.EnableAsync(Ct);

		// Assert
		Assert.Equal(1, transport.Writes.Count(static write => write == SECRET + "\n"));
		Assert.NotNull(secretWrittenAt);
		Assert.True(secretWrittenAt - askedAt >= _questionDelay, "The secret was typed before the device asked for it.");
		Assert.True(await session.IsEnabledAsync(Ct));
	}
}
