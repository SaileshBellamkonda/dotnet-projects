// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Drivers.Arista;

/// <summary>
/// Tests of the configuration prompt that ends the entry to the configuration mode of the <c>arista_eos</c> driver, judged by how the call ends: which texts end the read and which do not.
/// </summary>
/// <remarks>
/// The scripted device is the one of the test kit with one change: its answer to <c>configure terminal</c> is the text of the row, while the device itself enters the configuration mode, so the mode check that follows the read finds the device in it. A text that does not end in a
/// configuration prompt is never read to its end, so the call fails on the read timeout.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class AristaConfigPromptTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies, for each text of the table, that the entry to the configuration mode ends at a configuration prompt that is followed by blanks only, and at no other text: a prompt of the pending session, a prompt followed by text, a prompt in another letter case and a
	/// privileged prompt do not end the read, so the call fails on the read timeout.
	/// </summary>
	/// <param name="reply">The text that the device prints after the <c>configure terminal</c> command.</param>
	/// <param name="ends">Whether the read ends at the text.</param>
	[Theory]
	[InlineData("configure terminal\r\narista1(config)#", true)]
	[InlineData("configure terminal\r\narista1(config)# ", true)]
	[InlineData("configure terminal\r\narista1(config)#\t ", true)]
	[InlineData("configure terminal\r\narista1(config-if-Et1)#", true)]
	[InlineData("configure terminal\r\narista1(Config)#", false)]
	[InlineData("configure terminal\r\narista1(s1)#", false)]
	[InlineData("configure terminal\r\narista1(config)# show", false)]
	[InlineData("configure terminal\r\narista1(config)#\r\nshow", false)]
	[InlineData("configure terminal\r\narista1#", false)]
	public async Task EnterConfigModeAsync_ReadsToAConfigurationPromptAtTheEndOfTheText(string reply, bool ends)
	{
		// Arrange
		ArgumentNullException.ThrowIfNull(reply);
		EosScript device = new("arista1", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		Func<string, IReadOnlyList<ScriptChunk>?> inner = transport.Responder!;
		transport.Responder = write =>
		{
			IReadOnlyList<ScriptChunk>? answer = inner(write);
			return write == "configure terminal\n" ? [new ScriptChunk(reply)] : answer;
		};
		await using DeviceSession session = await TestSessions.OpenAsync("arista_eos", transport, _time);

		// Act
		Task<string> enter = session.EnterConfigModeAsync(null, Ct);

		// Assert
		if (ends)
		{
			string output = await enter;
			Assert.EndsWith(reply[(reply.LastIndexOf('\n') + 1)..].TrimEnd(), output.TrimEnd(), StringComparison.Ordinal);
			Assert.True(device.InConfig);
		}
		else
		{
			_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => enter);
		}
	}
}
