// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the <c>vyos</c> driver against the byte streams a real VyOS 2026.03 printed (see <see cref="VyosCaptures"/>) that read the internals of the session: the base prompt derived from the long login banner, the check of the configuration mode against the real
/// <c>[edit]\r\r\nadmin@n1# </c> prompt and the save entry point.
/// </summary>
/// <remarks>
/// The device here is a table of captured replies, not a simulator: <see cref="VyosScript"/> keeps the simplified framing of the older tests, and this class keeps the real one. The driver and its platform belong to the Vyos package, whose test project holds the tests of the real
/// device that need the public surface only (the rejected lines, the commit, the refusal to exit, the retrieval and the save through a configuration set). The driver of the session is the one of the public registry.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class VyosRealDeviceTests
{
	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that session preparation finds the prompt behind the real banner (including the <c>Last login</c> line that ends in <c>\r\r\n</c>) and derives <c>admin@n1</c> as the base
	/// prompt: the host name is the node name, not <c>vyos</c>. Pin.
	/// </summary>
	[Theory]
	[InlineData(VyosCaptures.INITIAL)]
	[InlineData(VyosCaptures.INITIAL_RELOGIN)]
	public async Task OpenAsync_WithTheRealBanner_DerivesUserAtNodeNameAsTheBasePrompt(string banner)
	{
		// Arrange
		RealVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time, banner);

		// Act
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Assert
		Assert.Equal("vyos", session.Driver.Platform.Name);
		Assert.Equal(VyosCaptures.BASE_PROMPT, session.BasePrompt);
		Assert.Equal(["\n", "\n", "set terminal width 512\n", "set terminal length 0\n"], transport.Writes);
	}

	/// <summary>
	/// Verifies that <c>configure</c> is recognized by the real <c>[edit]\r\r\nadmin@n1# </c> prompt (the <c>\r\r\n</c> after <c>[edit]</c> included) and that <c>exit</c> from a clean
	/// candidate returns to the operational prompt. Pin.
	/// </summary>
	[Fact]
	public async Task EnterAndExitConfigModeAsync_WithTheRealEditPrompt_RoundTrips()
	{
		// Arrange
		RealVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string enterOutput = await session.EnterConfigModeAsync(null, Ct);
		bool inConfig = await session.IsInConfigModeAsync(Ct);
		await session.ExitConfigModeAsync(Ct);
		bool stillInConfig = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.Contains("[edit]", enterOutput, StringComparison.Ordinal);
		Assert.True(inConfig);
		Assert.False(stillInConfig);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that the mode check waits for the answer to the Enter key when the device is slow (250 ms, as in <see cref="RealVyos.LateRepaint"/>) and reports the right mode in both modes. Pin.
	/// </summary>
	[Fact]
	public async Task IsInConfigModeAsync_WhenTheDeviceAnswersTheEnterKeyLate_ReportsTheModeOfTheAnswer()
	{
		// Arrange
		RealVyos device = new() { LateRepaint = true };
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		bool beforeConfigure = await session.IsInConfigModeAsync(Ct);
		await session.EnterConfigModeAsync(null, Ct);
		bool afterConfigure = await session.IsInConfigModeAsync(Ct);

		// Assert
		Assert.False(beforeConfigure);
		Assert.True(afterConfigure);
	}

	/// <summary>
	/// Verifies that a save is accepted when the device answers like a real VyOS 2026.03: nothing but the prompt (no <c>Done</c>). The earlier driver required <c>Done</c> and rejected every
	/// real save. Fails on it.
	/// </summary>
	[Fact]
	public async Task SaveConfigAsync_WithTheRealSilentReply_SavesAndLeavesConfigMode()
	{
		// Arrange
		RealVyos device = new();
		ScriptedDeviceTransport transport = device.Attach(_time);
		await using DeviceSession session = await TestSessions.OpenAsync("vyos", transport, _time);

		// Act
		string output = await session.SaveConfigAsync(cancellationToken: Ct);

		// Assert
		Assert.Contains("save", transport.Writes.Select(static write => write.Trim()));
		Assert.Equal(1, device.SaveCount);
		Assert.DoesNotContain("Done", output, StringComparison.Ordinal);
		Assert.False(device.InConfig);
	}

	/// <summary>A device that answers with the captured replies of a real VyOS, keeping the configuration mode.</summary>
	private sealed class RealVyos
	{
		/// <summary>Gets whether the session is in configuration mode.</summary>
		public bool InConfig { get; private set; }

		/// <summary>Gets or sets whether the device repaints its prompt and the typed line after the echo of <c>set terminal length 0</c> (150 ms later, no prompt behind it yet) and answers a bare Enter 250 ms late.</summary>
		public bool LateRepaint { get; set; }

		/// <summary>Gets how many saves succeeded.</summary>
		public int SaveCount { get; private set; }

		private string Prompt => InConfig ? VyosCaptures.CONFIG_PROMPT : VyosCaptures.OPERATIONAL_PROMPT;

		/// <summary>Creates a transport positioned at the banner and the first prompt.</summary>
		/// <param name="time">The fake clock.</param>
		/// <param name="banner">The login output up to and including the first prompt.</param>
		/// <returns>The transport.</returns>
		public ScriptedDeviceTransport Attach(ManualTimeProvider time, string banner = VyosCaptures.INITIAL)
		{
			ScriptedDeviceTransport transport = new(time, VyosCaptures.OPERATIONAL_PROMPT)
			{
				Responder = Respond,
			};
			transport.Emit(banner);
			return transport;
		}

		private static IReadOnlyList<ScriptChunk> Say(string text) => [new ScriptChunk(text)];

		private IReadOnlyList<ScriptChunk> Respond(string data)
		{
			string line = data.TrimEnd('\r', '\n');
			string echo = line + "\r\n";

			switch (line)
			{
				case "":
					return LateRepaint ? [new ScriptChunk("\r\n" + Prompt, TimeSpan.FromMilliseconds(250))] : Say("\r\n" + Prompt);

				case "set terminal width 512":
					return Say(VyosCaptures.SET_TERMINAL_WIDTH);

				case "set terminal length 0":
					return LateRepaint
						? [new ScriptChunk("set terminal length 0\r\n"), new ScriptChunk(VyosCaptures.BASE_PROMPT + ":~$ set terminal length 0", TimeSpan.FromMilliseconds(150))]
						: Say(VyosCaptures.SET_TERMINAL_LENGTH);

				case "configure":
					InConfig = true;
					return Say(VyosCaptures.CONFIGURE);

				case "save":
					SaveCount++;
					return Say(VyosCaptures.SAVE);

				case "exit":
					if (!InConfig)
					{
						return Say(echo);
					}

					InConfig = false;
					return Say(echo + "exit\r\n" + VyosCaptures.OPERATIONAL_PROMPT);
			}

			return Say(echo + Prompt);
		}
	}
}
