// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The part of <see cref="ScriptedTelnetLoginTests"/> with the row that reads the session log written through <see cref="NetTillerOptions.SessionLogDirectory"/>.
/// </summary>
public sealed partial class ScriptedTelnetLoginTests
{
	/// <summary>
	/// Verifies that a session log written through the public <see cref="NetTillerOptions.SessionLogDirectory"/> option never contains the
	/// login password, end to end over a real socket. Complements (does not duplicate) the no-socket
	/// <c>DialogLoginSafetyTests.DialogLoginAsync_PasswordIsMaskedInTheTranscript_ButOrdinaryTextIsNot</c> and
	/// <c>DialogLoginStateMachineTests</c>, which drive <see cref="DeviceConnectionOptions.TranscriptRecordsWrites"/> directly: that flag has
	/// no public equivalent on <see cref="NetTillerOptions"/>, so writes (including the password) are never recorded by a client built this
	/// way, and the log can only ever contain what the device itself printed back — this test proves that stays true through the whole
	/// public pipeline, not just that a masking rule exists.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task SendCommandAsync_WithASessionLogDirectory_NeverWritesThePasswordToTheLogFile()
	{
		// Arrange
		string directory = Path.Combine(Path.GetTempPath(), "nettiller-telnet-sessionlog-" + Guid.NewGuid().ToString("N"));
		CancellationToken testToken = TestContext.Current.CancellationToken;
		try
		{
			using ScriptedTelnetRig rig = ScriptedTelnetRig.Start("cisco_ios", configure: options => options.SessionLogDirectory = directory);

			// Act
			CommandResult result = await rig.Client.SendCommandAsync(rig.Target, rig.Scenario.ShowCommand, cancellationToken: testToken);

			// Assert
			Assert.Contains(rig.Scenario.ShowExpected, result.Output, StringComparison.Ordinal);
			string logFile = Assert.Single(Directory.GetFiles(directory));
			string log = await File.ReadAllTextAsync(logFile, testToken);
			Assert.Contains("goldbull.nettiller.transcript/1", log, StringComparison.Ordinal);
			Assert.DoesNotContain(ScriptedCredentials.PASSWORD, log, StringComparison.Ordinal);
		}
		finally
		{
			if (Directory.Exists(directory))
			{
				Directory.Delete(directory, recursive: true);
			}
		}
	}
}
