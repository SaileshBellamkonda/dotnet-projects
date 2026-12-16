// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Cisco;

public sealed partial class IosFileCheckTests
{
	#region Digest

	/// <summary>
	/// Verifies that the digest is exactly thirty-two hexadecimal digits after the equals sign, and is returned as printed, in capitals too.
	/// </summary>
	/// <param name="printed">The digest the device prints.</param>
	[Theory]
	[InlineData(DIGEST)]
	[InlineData("0123456789ABCDEF0123456789ABCDEF")]
	public async Task GetRemoteHashAsync_WithThirtyTwoHexDigits_ReturnsThemAsPrinted(string printed)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, "verify /md5 (" + IMAGE + ") = " + printed + "\r\n", device.Script.Prompt));

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, IMAGE, Ct);

		// Assert
		Assert.Equal(printed, hash);
	}

	/// <summary>
	/// Verifies that the first line with a digest is the one that counts when the device prints more than one.
	/// </summary>
	[Fact]
	public async Task GetRemoteHashAsync_WithTwoDigestLines_ReturnsTheFirst()
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		string body = "verify /md5 (" + IMAGE + ") = " + DIGEST + "\r\nverify /md5 (" + IMAGE + ") = fedcba9876543210fedcba9876543210\r\n";
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, body, device.Script.Prompt));

		// Act
		string hash = await _platform.GetRemoteHashAsync(session, IMAGE, Ct);

		// Assert
		Assert.Equal(DIGEST, hash);
	}

	/// <summary>
	/// Verifies that text which is not a digest after an equals sign is an error and not a digest: too short, too long, not hexadecimal, no equals sign, a bare digest line, and an error reply.
	/// </summary>
	/// <param name="body">What the device prints for the command.</param>
	[Theory]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcde\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdef0\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) = 0123456789abcdef0123456789abcdez\r\n")]
	[InlineData("verify /md5 (flash:/image.bin) 0123456789abcdef0123456789abcdef\r\n")]
	[InlineData("0123456789abcdef0123456789abcdef\r\n")]
	[InlineData("%Error verifying flash:/image.bin\r\n")]
	public async Task GetRemoteHashAsync_WithTextThatIsNotADigest_Throws(string body)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		transport.On("verify /md5 " + IMAGE + "\n", Reply("verify /md5 " + IMAGE, body, device.Script.Prompt));

		// Act
		DeviceFileTransferException failure = await Assert.ThrowsAsync<DeviceFileTransferException>(() => _platform.GetRemoteHashAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(NetTillerFailureKind.FileTransferFailed, failure.FailureKind);
		Assert.DoesNotContain("0123456789", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("image.bin", failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies how long the digest may take: three hundred seconds from the write, however far apart the pieces of progress output are, and the echo of the command must come within the read timeout of the session.
	/// </summary>
	/// <param name="seconds">When the digest line arrives.</param>
	/// <param name="dotEvery">How many seconds apart the progress dots arrive, or zero for none.</param>
	/// <param name="succeeds">Whether the digest is read.</param>
	/// <param name="expectedSeconds">How many seconds after the write the call ends: the arrival of the digest when it is read, three hundred seconds when the wait runs out.</param>
	[Theory]
	[InlineData(299, 5, true, 299)]
	[InlineData(300, 5, true, 300)]
	[InlineData(301, 5, false, 300)]
	[InlineData(100, 11, true, 100)]
	public async Task GetRemoteHashAsync_WaitsUpToThreeHundredSecondsForTheResult(int seconds, int dotEvery, bool succeeds, int expectedSeconds)
	{
		// Arrange
		(DeviceSession session, ScriptedDeviceTransport transport, CiscoIosFileDevice device) = await OpenAsync();
		await using DeviceSession scope = session;
		List<ScriptChunk> chunks = [new ScriptChunk("verify /md5 " + IMAGE + "\r\n")];
		for (int at = dotEvery; dotEvery > 0 && at < seconds; at += dotEvery)
		{
			chunks.Add(new ScriptChunk(".", TimeSpan.FromSeconds(at)));
		}

		chunks.Add(new ScriptChunk("verify /md5 (" + IMAGE + ") = " + DIGEST + "\r\n" + device.Script.Prompt, TimeSpan.FromSeconds(seconds)));
		TimeSpan wroteAt = TimeSpan.Zero;
		_ = transport.OnRegex(
			"^" + Regex.Escape("verify /md5 " + IMAGE + "\n") + "$",
			_ =>
			{
				wroteAt = _time.Elapsed;
				return chunks;
			});

		// Act
		Exception? failure = await Record.ExceptionAsync(() => _platform.GetRemoteHashAsync(session, IMAGE, Ct));

		// Assert
		Assert.Equal(succeeds, failure is null);
		Assert.True(failure is null || failure is DeviceReadTimeoutException);
		Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), _time.Elapsed - wroteAt);
	}

	#endregion
}
