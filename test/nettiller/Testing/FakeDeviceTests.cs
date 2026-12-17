// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Tests of the fake device: the state it models (running, candidate, commit, rollback, persistence) and the faults around a commit, driven through the character channel that a session uses, and what the device and its channel promise to the code that reads them.
/// The session protocol and the drivers that reach the device are tested in the other parts of this class.
/// </summary>
/// <remarks>
/// A test connects with <see cref="InMemoryDevice.Attach"/>, says a line with <see cref="SayAsync"/> and reads the device and the clock afterwards. Every expected text is a literal: the tests do not read the constants of the device.
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class FakeDeviceTests : IAsyncDisposable
{
	private readonly ManualTimeProvider _time = new();

	private readonly List<IDeviceTransport> _channels = [];

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		foreach (IDeviceTransport channel in _channels)
		{
			await channel.DisposeAsync();
		}

		await DisposeProvidersAsync();
	}

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>Writes one line and reads what the device answers: the answer is readable as soon as the write returns, so the wait only reports it.</summary>
	private static async Task<string> SayAsync(IDeviceTransport channel, string line)
	{
		await channel.WriteAsync(line + "\n", Ct);
		_ = await channel.WaitForDataAsync(TimeSpan.FromSeconds(1), Ct);
		return channel.ReadAvailable();
	}

	/// <summary>Connects to a device that has just been created and reads the banner off the channel.</summary>
	private (InMemoryDevice Device, IDeviceTransport Channel) Connect(string name = "lab1")
	{
		InMemoryDevice device = new(name);
		return (device, Open(device));
	}

	private IDeviceTransport Open(InMemoryDevice device)
	{
		IDeviceTransport channel = device.Attach(_time);
		_channels.Add(channel);
		_ = channel.ReadAvailable();
		return channel;
	}

	/// <summary>Connects to a new device and enters configuration mode.</summary>
	private async Task<(InMemoryDevice Device, IDeviceTransport Channel)> ConfigureAsync()
	{
		(InMemoryDevice device, IDeviceTransport channel) = Connect();
		_ = await SayAsync(channel, "configure");
		return (device, channel);
	}

	/// <summary>Stages the lines and commits them in one go on a channel that is in configuration mode.</summary>
	private static async Task CommitAsync(IDeviceTransport channel, params IEnumerable<string> lines)
	{
		foreach (string line in lines)
		{
			_ = await SayAsync(channel, line);
		}

		_ = await SayAsync(channel, "commit");
	}

	#region The dialogue

	/// <summary>
	/// Verifies that a connection starts at a banner and the prompt outside configuration mode, on a device whose configuration is empty.
	/// </summary>
	[Fact]
	public void Attach_OnANewDevice_ReadsTheBannerAndTheExecPrompt()
	{
		// Arrange
		InMemoryDevice device = new("lab1");

		// Act
		IDeviceTransport channel = device.Attach(_time);
		_channels.Add(channel);
		string banner = channel.ReadAvailable();

		// Assert
		Assert.Equal("Welcome\r\nlab1>", banner);
		Assert.Equal("lab1", device.Name);
		Assert.Empty(device.Running);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Startup);
		Assert.Empty(device.Rejected);
		Assert.Empty(device.Ports);
		Assert.Equal((0, 0, 0), (device.Commits, device.Rollbacks, device.Saves));
		Assert.False(device.AwaitsConfirmation);
		Assert.Equal(InMemoryDeviceFault.None, device.Fault);
	}

	/// <summary>
	/// Verifies that <c>configure</c>, and only that exact line, enters configuration mode, whose prompt differs from the exec prompt.
	/// </summary>
	/// <param name="line">The line the session writes.</param>
	/// <param name="prompt">The prompt that the device ends its answer with.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("configure", "lab1(cfg)#")]
	[InlineData("configure terminal", "lab1>")]
	[InlineData("Configure", "lab1>")]
	public async Task Say_Configure_EntersConfigurationModeOnlyForTheExactLine(string line, string prompt)
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();

		// Act
		string answer = await SayAsync(channel, line);

		// Assert
		Assert.Equal(line + "\r\n" + prompt, answer);
	}

	/// <summary>
	/// Verifies that a line outside configuration mode is only echoed and changes nothing, whatever it is: not a commit, a save, a rollback, an exit, a staged line or a refused one.
	/// </summary>
	/// <param name="line">The line the session writes.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("show version")]
	[InlineData("commit")]
	[InlineData("save")]
	[InlineData("rollback")]
	[InlineData("exit")]
	[InlineData("set a")]
	[InlineData("bad thing")]
	public async Task Say_OutsideConfigurationMode_OnlyEchoesTheLine(string line)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = Connect();

		// Act
		string answer = await SayAsync(channel, line);

		// Assert
		Assert.Equal(line + "\r\nlab1>", answer);
		Assert.Empty(device.Candidate);
		Assert.Empty(device.Rejected);
		Assert.Equal((0, 0, 0), (device.Commits, device.Rollbacks, device.Saves));
	}

	/// <summary>
	/// Verifies that an empty line is answered with the prompt alone, in both modes.
	/// </summary>
	/// <param name="configure">Whether the connection is in configuration mode.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData(false, "lab1>")]
	[InlineData(true, "lab1(cfg)#")]
	public async Task Say_AnEmptyLine_IsAnsweredWithThePromptOnly(bool configure, string prompt)
	{
		// Arrange
		(_, IDeviceTransport channel) = Connect();
		if (configure)
		{
			_ = await SayAsync(channel, "configure");
		}

		// Act
		string answer = await SayAsync(channel, string.Empty);

		// Assert
		Assert.Equal(prompt, answer);
	}

	/// <summary>
	/// Verifies that a line that ends in a carriage return and a line feed is the same command as one that ends in a line feed.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ALineEndingInCarriageReturnAndLineFeed_IsTheSameCommand()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = Connect();

		// Act
		await channel.WriteAsync("configure\r\n", Ct);
		await channel.WriteAsync("set a\r\n", Ct);
		string answer = channel.ReadAvailable();

		// Assert
		Assert.Equal("configure\r\nlab1(cfg)#set a\r\nlab1(cfg)#", answer);
		Assert.Equal(["set a"], device.Candidate);
	}

	/// <summary>
	/// Verifies that a line entered in configuration mode is staged in the candidate, in order, and not in the running configuration.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_AConfigurationLine_IsStagedInTheCandidateAndNotRunning()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();

		// Act
		string first = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");

		// Assert
		Assert.Equal("set a\r\nlab1(cfg)#", first);
		Assert.Equal(["set a", "set b"], device.Candidate);
		Assert.Empty(device.Running);
	}

	/// <summary>
	/// Verifies that a line that starts with <c>bad </c> is refused and kept apart from the candidate, and that a word that only begins with the same letters is staged like any other line.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ALineStartingWithBad_IsRefusedAndKeptApart()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();

		// Act
		string refused = await SayAsync(channel, "bad thing");
		_ = await SayAsync(channel, "badge 5");

		// Assert
		Assert.Equal("bad thing\r\n% Error: rejected\r\nlab1(cfg)#", refused);
		Assert.Equal(["bad thing"], device.Rejected);
		Assert.Equal(["badge 5"], device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>diff</c> prints the candidate and changes nothing, and prints nothing for an empty one.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_Diff_PrintsTheCandidateAndChangesNothing()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		string empty = await SayAsync(channel, "diff");
		_ = await SayAsync(channel, "set a");
		_ = await SayAsync(channel, "set b");

		// Act
		string printed = await SayAsync(channel, "diff");

		// Assert
		Assert.Equal("diff\r\nlab1(cfg)#", empty);
		Assert.Equal("diff\r\nset a\r\nset b\r\nlab1(cfg)#", printed);
		Assert.Equal(["set a", "set b"], device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>discard</c> empties the candidate and stays in configuration mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_Discard_EmptiesTheCandidateAndStaysInConfigurationMode()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "discard");

		// Assert
		Assert.Equal("discard\r\nlab1(cfg)#", answer);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that <c>exit</c> and <c>end</c> leave configuration mode and keep the candidate, which is still there when the connection enters configuration mode again.
	/// </summary>
	/// <param name="leave">The command that leaves configuration mode.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("exit")]
	[InlineData("end")]
	public async Task Say_ExitOrEnd_LeavesConfigurationModeAndKeepsTheCandidate(string leave)
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string left = await SayAsync(channel, leave);
		string diff = await SayAsync(channel, "configure") + await SayAsync(channel, "diff");

		// Assert
		Assert.Equal(leave + "\r\nlab1>", left);
		Assert.Equal(["set a"], device.Candidate);
		Assert.Equal("configure\r\nlab1(cfg)#diff\r\nset a\r\nlab1(cfg)#", diff);
	}

	/// <summary>
	/// Verifies that <c>exit discard</c> leaves configuration mode and empties the candidate.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Say_ExitDiscard_LeavesConfigurationModeAndEmptiesTheCandidate()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport channel) = await ConfigureAsync();
		_ = await SayAsync(channel, "set a");

		// Act
		string answer = await SayAsync(channel, "exit discard");

		// Assert
		Assert.Equal("exit discard\r\nlab1>", answer);
		Assert.Empty(device.Candidate);
	}

	/// <summary>
	/// Verifies that the mode belongs to the connection and the candidate to the device: a second connection starts outside configuration mode and sees what the first one staged, and the first one stays in configuration mode.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Attach_ASecondConnection_StartsOutsideConfigurationModeAndSharesTheCandidate()
	{
		// Arrange
		(InMemoryDevice device, IDeviceTransport first) = await ConfigureAsync();
		_ = await SayAsync(first, "set a");
		IDeviceTransport second = device.Attach(_time);
		_channels.Add(second);

		// Act
		string banner = second.ReadAvailable();
		string diff = await SayAsync(second, "configure") + await SayAsync(second, "diff");
		string firstPrompt = await SayAsync(first, string.Empty);

		// Assert
		Assert.Equal("Welcome\r\nlab1>", banner);
		Assert.Equal("configure\r\nlab1(cfg)#diff\r\nset a\r\nlab1(cfg)#", diff);
		Assert.Equal("lab1(cfg)#", firstPrompt);
	}

	#endregion
}
