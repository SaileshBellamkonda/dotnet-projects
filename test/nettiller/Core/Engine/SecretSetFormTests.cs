// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Engine;

/// <summary>
/// Tests of the forms in which a secret reaches the text of a session: as it is typed, and with the line ends the session reads.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SecretSetFormTests
{
	private const string MASK = SecretSet.MASK;

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies that the enable secret is masked as it is typed, without its trailing white space, and as it was configured.
	/// </summary>
	[Fact]
	public void Scrub_WithAnEnableSecretThatEndsInWhiteSpace_MasksTheTypedFormToo()
	{
		// Arrange
		SecretSet secrets = new(null, "en4ble-secret  ");
		string typed = secrets.TextToType(DriverSecret.PrivilegedModeSecret, "\n");

		// Act
		string echoed = secrets.Scrub("echo " + typed);
		string configured = secrets.Scrub("x en4ble-secret  y");

		// Assert
		Assert.Equal($"echo {MASK}\n", echoed);
		Assert.Equal($"x {MASK}y", configured);
	}

	/// <summary>
	/// Verifies that a set without secrets has no longest one, and that a kind it does not know has no secret to type.
	/// </summary>
	[Fact]
	public void Set_WithoutSecrets_HasNoLengthAndNoSecretOfAnUnknownKind()
	{
		// Arrange
		SecretSet secrets = new(null, null);

		// Act
		int longest = secrets.LongestLength;
		bool unknown = secrets.Has((DriverSecret)int.MaxValue);

		// Assert
		Assert.Equal(0, longest);
		Assert.False(unknown);
	}

	/// <summary>
	/// Verifies that a secret with line breaks is masked whichever line end the text carries.
	/// </summary>
	/// <param name="secret">The secret as configured.</param>
	/// <param name="printed">The secret as the text carries it.</param>
	[Theory]
	[InlineData("line-one\r\nline-two", "line-one\nline-two")]
	[InlineData("line-one\nline-two", "line-one\r\nline-two")]
	[InlineData("line-one\r\nline-two", "line-one\rline-two")]
	[InlineData("line-one\rline-two", "line-one\nline-two")]
	[InlineData("line-one\r\nline-two\nend", "line-one\r\nline-two\nend")]
	[InlineData("line-one\r\nline-two\nend", "line-one\nline-two\nend")]
	public void Scrub_WithASecretThatHoldsALineBreak_MasksEveryLineEndForm(string secret, string printed)
	{
		// Arrange
		SecretSet secrets = new(null, null, [secret]);

		// Act
		string scrubbed = secrets.Scrub($"x {printed} y");

		// Assert
		Assert.Equal($"x {MASK} y", scrubbed);
	}

	/// <summary>
	/// Verifies that a session whose normalized output has a line separator of its own keeps a key that the device prints out of the transcript.
	/// </summary>
	[Fact]
	public async Task Session_WithALineSeparatorOfItsOwn_MasksAKeyThatTheDevicePrints()
	{
		// Arrange
		CiscoIosScript script = new(startPrivileged: true);
		script.ShowOutputs["show key"] = ["line-one", "line-two"];
		ScriptedDeviceTransport transport = script.Attach(_time);
		RecordingTranscriptSink sink = new();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivateKey = "line-one\nline-two",
			OutputNewLine = "|\n",
			TimeProvider = _time,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
			TranscriptSink = sink,
		};

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync(transport, options))
		{
			_ = await session.SendCommandAsync("show key", cancellationToken: TestContext.Current.CancellationToken);
		}

		// Assert
		Assert.Contains(MASK, sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.DoesNotContain("line-one", sink.Transcript.ReadText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a key configured with CRLF line breaks is masked in the recorded session text, with its closing line break printed by the device and without it (a value quoted in a line of a configuration).
	/// </summary>
	/// <param name="printed">The line the device prints after the first line of the key.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("line-two-of-key")]
	[InlineData("line-two-of-key\" trailer")]
	public async Task Session_WithAKeyThatHoldsCrLfLineBreaks_MasksItInTheRecordedText(string printed)
	{
		// Arrange
		CiscoIosScript script = new(startPrivileged: true);
		script.ShowOutputs["show key"] = ["key \"line-one-of-key", printed];
		ScriptedDeviceTransport transport = script.Attach(_time);
		RecordingTranscriptSink sink = new();
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "cisco_ios",
			Username = "netops",
			Password = TestSessions.PASSWORD,
			PrivateKey = "line-one-of-key\r\nline-two-of-key\r\n",
			TimeProvider = _time,
			DriverRegistry = AllDrivers.Registry,
			Transport = TransportDescriptor.ForSshLike(),
			TranscriptSink = sink,
		};

		// Act
		await using (DeviceSession session = await TestSessions.OpenAsync(transport, options))
		{
			_ = await session.SendCommandAsync("show key", cancellationToken: TestContext.Current.CancellationToken);
		}

		// Assert
		Assert.Contains(MASK, sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.DoesNotContain("line-one-of-key", sink.Transcript.ReadText, StringComparison.Ordinal);
		Assert.DoesNotContain("line-two-of-key", sink.Transcript.ReadText, StringComparison.Ordinal);
	}
}
