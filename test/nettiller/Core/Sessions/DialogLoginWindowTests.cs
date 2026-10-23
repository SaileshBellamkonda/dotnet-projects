// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Sessions;

/// <summary>
/// Tests of the quiet windows of the login dialog: which reads of the login wait for a silent channel before the login writes again, and which do not.
/// </summary>
/// <remarks>
/// <para>
/// A read of the login that ends at a prompt waits for the setup settle time (200 ms by default) before anything is written, so a prompt that the device draws again, the rest of a prompt that arrives in
/// pieces, or a banner whose text only looks like a prompt at the end of a piece, is seen first: the last prompt wins. The prompt for the password that answers the user name is the one read without a
/// window: the device asks for the password in answer to what the login typed, and prints nothing more until it gets it.
/// </para>
/// <para>
/// The device of these tests answers at once, so the fake clock makes every window exact. The platform is a description of its own (<c>lab</c>), like the one of <see cref="DialogLoginFlowTests"/>.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DialogLoginWindowTests
{
	private const string LAB = "lab";

	private static readonly TimeSpan _settle = TimeSpan.FromMilliseconds(200);

	private static readonly TimeSpan _gap = TimeSpan.FromMilliseconds(100);

	private readonly ManualTimeProvider _time = new();

	private readonly List<TimeSpan> _writtenAt = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static PlatformDescriptor Lab() =>
		CiscoDescriptors.Common with
		{
			Name = "lab",
			AcceptedLogins = [TransportLoginStyle.TransportAuthenticated, TransportLoginStyle.InBandDialog],
			DialogLogin = new DialogLoginSpec(),
		};

	private DeviceConnectionOptions Options(string? username = "netops") =>
		TestSessions.Options(LAB, _time, username: username, driverRegistry: DeviceDriverRegistry.CreateBuilder().Add(LAB, static () => new DescriptorDriver(Lab())).Build(), protocol: TransportDescriptor.ForTelnetLike());

	// A device that asks for the password after the user name and shows its prompt after the password. What it prints after each answer can be replaced, and the fake time of every write is noted.
	private ScriptedDeviceTransport LoginDevice(IReadOnlyList<ScriptChunk>? afterUserName = null, IReadOnlyList<ScriptChunk>? afterPassword = null)
	{
		ScriptedDeviceTransport transport = TestSessions.NewTransport(_time, prompt: "router#");
		bool loggedIn = false;
		transport.Responder = write =>
		{
			_writtenAt.Add(_time.Elapsed);
			if (loggedIn)
			{
				return null;
			}

			string line = write.TrimEnd('\r', '\n');
			if (line == "netops")
			{
				return afterUserName ?? [new ScriptChunk("netops\r\nPassword: ")];
			}

			if (line == TestSessions.PASSWORD)
			{
				loggedIn = true;
				return afterPassword ?? [new ScriptChunk("\r\nrouter#")];
			}

			return [];
		};
		return transport;
	}

	/// <summary>
	/// Verifies that the prompt for the password that answers the user name gets no quiet window: the password is typed at the moment the prompt arrives, and only the prompt for the user name, the first text
	/// of the connection, cost a window before it.
	/// </summary>
	[Fact]
	public async Task DialogLogin_ThePasswordPromptThatAnswersTheUserName_IsAnsweredWithoutAWindow()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice();
		_ = transport.Emit("Username: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(3));
		Assert.Equal([_settle, _settle], _writtenAt.Take(2));
	}

	/// <summary>
	/// Verifies that a device that draws the prompt for the user name again a moment later, before anything was typed, gets the user name once: the window after the first prompt sees the second, and the
	/// last prompt wins.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheDeviceDrawsTheUserNamePromptAgainWithinTheWindow_TypesTheUserNameOnce()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice();
		_ = transport.Emit("Username: ").EmitAfter(_gap, "\r\nUsername: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(3));
		Assert.Equal(_gap + _settle, _writtenAt[0]);
	}

	/// <summary>
	/// Verifies that a prompt for the user name that arrives in two pieces (<c>User</c>, then <c>name: </c>) is answered once, after the whole prompt is there.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheUserNamePromptArrivesInTwoPieces_TypesTheUserNameOnceAfterTheWholePrompt()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice();
		_ = transport.Emit("User").EmitAfter(_gap, "name: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(3));
		Assert.Equal(_gap + _settle, _writtenAt[0]);
	}

	/// <summary>
	/// Verifies that a banner the device prints after the prompt for the user name does not disturb the login: the user name is typed once when the channel is quiet, the banner is read before the prompt for
	/// the password, and the password is typed once.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenABannerFollowsTheUserNamePrompt_TypesEachAnswerOnce()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice();
		_ = transport.Emit("Username: ").EmitAfter(_gap, "\r\nThis device is monitored. Disconnect now if you are not authorized.\r\n");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(3));
		Assert.Equal(_gap + _settle, _writtenAt[0]);
	}

	/// <summary>
	/// Verifies that a banner whose first piece ends in text that looks like the prompt for the user name (<c>Please login:</c>) is not answered: the rest of the banner and the real prompt arrive within the
	/// window, and the user name is typed once, at the real prompt.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenABannerPieceEndsLikeAUserNamePrompt_TypesTheUserNameAtTheRealPrompt()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice();
		_ = transport.Emit("Please login:").EmitAfter(_gap, " with your lab account.\r\n\r\nUsername: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Assert
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(3));
		Assert.Equal(_gap + _settle, _writtenAt[0]);
	}

	/// <summary>
	/// Verifies that a prompt for the password that comes before anything was typed (a login that asks for the password only) keeps its window: a banner whose first piece ends like the prompt is not
	/// answered with the password, which is typed once, at the real prompt.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenAPasswordOnlyBannerPieceEndsLikeThePrompt_TypesThePasswordAtTheRealPrompt()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice();
		_ = transport.Emit("Note: the password:").EmitAfter(_gap, " policy of the lab applies.\r\n\r\nPassword: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(username: null), Ct);

		// Assert
		Assert.Equal([TestSessions.PASSWORD + "\r", "\n"], transport.Writes.Take(2));
		Assert.Equal(_gap + _settle, _writtenAt[0]);
	}

	/// <summary>
	/// Verifies that a refusal that the device prints right after the password, together with a new prompt for the user name, ends the login: nothing is typed after the password, and the password is
	/// typed once.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheDeviceRefusesRightAfterThePassword_FailsWithoutTypingAnythingElse()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice(afterPassword: [new ScriptChunk("\r\n% Authentication failed\r\n\r\nUsername: ")]);
		_ = transport.Emit("Username: ");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, Options(), Ct));

		// Assert
		Assert.Contains("refused the credentials", failure.Message, StringComparison.Ordinal);
		Assert.Equal(["netops\r", TestSessions.PASSWORD + "\r"], transport.Writes);
	}

	/// <summary>
	/// Verifies that the first prompt of the device keeps its window: a device that draws the prompt again a moment after the login gets the first Enter key of the session only when the channel has been
	/// quiet for the settle time after the second prompt.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenTheDeviceDrawsItsPromptAgain_WritesTheFirstEnterOnlyWhenTheChannelIsQuiet()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice(afterPassword: [new ScriptChunk("\r\nrouter#"), new ScriptChunk("\r\nrouter#", _gap)]);
		_ = transport.Emit("Username: ");

		// Act
		await using DeviceSession session = await DeviceSession.CreateAsync(transport, Options(), Ct);

		// Assert
		Assert.Equal("\n", transport.Writes[2]);
		Assert.Equal(_gap + _settle, _writtenAt[2] - _writtenAt[1]);
	}

	/// <summary>
	/// Verifies that the password is typed once although the device draws the prompt for it a second time a moment after the user name: the second prompt comes after the password was typed, so it is a
	/// repeated question, and the login ends without typing the password again.
	/// </summary>
	[Fact]
	public async Task DialogLogin_WhenThePasswordPromptIsDrawnAgainAfterTheUserName_TypesThePasswordOnce()
	{
		// Arrange
		ScriptedDeviceTransport transport = LoginDevice(afterUserName: [new ScriptChunk("netops\r\nPassword: "), new ScriptChunk("\r\nPassword: ", _gap)]);
		_ = transport.Emit("Username: ");

		// Act
		DeviceAuthenticationException failure = await Assert.ThrowsAsync<DeviceAuthenticationException>(() => DeviceSession.CreateAsync(transport, Options(), Ct));

		// Assert
		Assert.Contains("asked for the credentials again", failure.Message, StringComparison.Ordinal);
		Assert.Equal(1, transport.Writes.Count(static write => write.Contains(TestSessions.PASSWORD, StringComparison.Ordinal)));
	}
}
