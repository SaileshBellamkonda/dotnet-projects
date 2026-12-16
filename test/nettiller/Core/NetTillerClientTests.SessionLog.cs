// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core;

public sealed partial class NetTillerClientTests
{
	#region Session log

	[GeneratedRegex(@"^\d{8}T\d{6}Z-[0-9a-f]{32}-1\.ndjson$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
	private static partial Regex TranscriptFileName();

	/// <summary>
	/// Verifies that with a session log directory each session writes an NDJSON file named from the UTC time of the time provider and the identifier of the session (the name holds no device name), with secrets masked.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WithASessionLogDirectory_WritesAMaskedTranscriptFile()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), $"nettiller-client-logs-{Guid.NewGuid():N}");
		try
		{
			Harness h = CreateHarness(o => o.SessionLogDirectory = directory);
			h.Farm.ConfigureLinux = static shell => shell.Outputs["echo secret"] = [$"leaked {TestSessions.PASSWORD} here"];

			// Act
			await h.Client.SendCommandAsync(new DeviceTarget(HOST, Name: "../core sw01"), "echo secret", cancellationToken: Ct);

			// Assert
			string file = Assert.Single(Directory.GetFiles(directory));
			Assert.Matches(TranscriptFileName(), Path.GetFileName(file));
			Assert.StartsWith("20260101T000000Z-", Path.GetFileName(file), StringComparison.Ordinal);
			Assert.DoesNotContain("sw01", Path.GetFileName(file), StringComparison.Ordinal);
			string transcript = await File.ReadAllTextAsync(file, Ct);
			Assert.Contains("leaked", transcript, StringComparison.Ordinal);
			Assert.DoesNotContain(TestSessions.PASSWORD, transcript, StringComparison.Ordinal);
			Assert.Contains("********", transcript, StringComparison.Ordinal);
		}
		finally
		{
			if (Directory.Exists(directory))
			{
				Directory.Delete(directory, recursive: true);
			}
		}
	}

	/// <summary>
	/// Verifies that a connection that fails leaves no session log file behind.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenConnectingFails_LeavesNoSessionLogFile()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), $"nettiller-client-logs-{Guid.NewGuid():N}");
		Harness h = CreateHarness(o => o.SessionLogDirectory = directory);
		h.Farm.Factory.FailNextConnect(new DeviceConnectionException("refused"));

		// Act
		await Assert.ThrowsAsync<DeviceConnectionException>(() => h.Client.SendCommandAsync(_linuxTarget, "uname -r", cancellationToken: Ct));

		// Assert
		Assert.False(Directory.Exists(directory));
	}

	#endregion
}
