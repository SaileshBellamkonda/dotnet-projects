// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the login name that the session factory sends to the SSH transport for a <c>mikrotik_routeros</c> device: RouterOS ignores the size of the pseudo terminal and pages by row, so the platform asks for
/// the terminal it needs with options after a plus sign in the login name (<c>admin+ct512w1000h</c>: no colours, no terminal detection, 512 columns, 1000 rows).
/// </summary>
/// <remarks>
/// <para>
/// The suffix is applied by <see cref="DeviceSessionFactory"/> from the description of the platform, to the user name the caller configured, unless that name already holds a plus sign (the caller then chose the
/// options). The tests open a session through the factory over a recording transport factory and read the request the factory built, because a session opened directly over a transport never sees the user name.
/// </para>
/// <para>
/// The suffix is the <c>LoginNameSuffix</c> member of the terminal spec of the platform description (a string, null for every other platform, validated to start with a plus sign and hold no white space; see
/// <see cref="MikroTikPlatformTests"/>). These tests pin the observable contract: the user name of the request.
/// </para>
/// </remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class MikroTikLoginNameTests
{
	private const string SIZE_OPTIONS = "+ct512w1000h";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that the factory appends the options to the configured user name for both keys of the platform, and sends nothing else of the credentials changed.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("mikrotik_routeros")]
	public async Task ConnectAsync_WithAPlainUserName_AppendsTheSizeOptions(string deviceType)
	{
		// Arrange
		RecordingSshFactory ssh = new(_time);
		DeviceSessionFactory factory = new([ssh]);
		DeviceConnectionOptions options = TestSessions.Options(deviceType, _time, username: "netops");

		// Act
		await using DeviceSession session = await factory.ConnectAsync(options, Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.Equal("netops" + SIZE_OPTIONS, request.Username);
		Assert.Equal(TestSessions.PASSWORD, request.Password);
		Assert.Equal(deviceType, request.DeviceType);
		Assert.StartsWith("[netops@CHR]", session.BasePrompt, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a user name that already holds a plus sign is sent as it is, whatever the options after it are: the caller chose them.
	/// </summary>
	/// <param name="userName">The configured user name.</param>
	[Theory]
	[InlineData("netops+ct")]
	[InlineData("netops+512w")]
	[InlineData("netops+ct200w500h")]
	[InlineData("netops+")]
	[InlineData("net+ops+ct")]
	public async Task ConnectAsync_WithAUserNameThatHasOptions_SendsItUnchanged(string userName)
	{
		// Arrange
		RecordingSshFactory ssh = new(_time);
		DeviceSessionFactory factory = new([ssh]);
		DeviceConnectionOptions options = TestSessions.Options("mikrotik_routeros", _time, username: userName);

		// Act
		await using DeviceSession session = await factory.ConnectAsync(options, Ct);

		// Assert
		Assert.Equal(userName, Assert.Single(ssh.Requests).Username);
		Assert.NotNull(session.BasePrompt);
	}

	/// <summary>
	/// Verifies that the options are RouterOS's alone: the same factory sends the user name of a Linux host as it was configured, while it appends the options for RouterOS.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_ForAnotherPlatform_DoesNotAppendTheOptions()
	{
		// Arrange
		RecordingSshFactory ssh = new(_time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		await using DeviceSession routerOs = await factory.ConnectAsync(TestSessions.Options("mikrotik_routeros", _time, username: "netops"), Ct);
		await using DeviceSession linux = await factory.ConnectAsync(TestSessions.Options("linux", _time, username: "netops"), Ct);

		// Assert
		Assert.NotNull(routerOs);
		Assert.NotNull(linux);
		Assert.Equal(["netops" + SIZE_OPTIONS, "netops"], ssh.Requests.Select(static request => request.Username));
	}

	/// <summary>
	/// Verifies that the terminal the request asks for is the one of the platform description (the options do not replace it), and that a session over the sized terminal never pages: no write of the open is a
	/// key for the pager.
	/// </summary>
	[Fact]
	public async Task ConnectAsync_ForRouterOs_KeepsTheTerminalOfTheDescriptionAndWritesNoPagerKey()
	{
		// Arrange
		RecordingSshFactory ssh = new(_time);
		DeviceSessionFactory factory = new([ssh]);
		DeviceDriver driver = AllDrivers.Registry.Resolve("mikrotik_routeros");

		// Act
		await using DeviceSession session = await factory.ConnectAsync(TestSessions.Options("mikrotik_routeros", _time, username: "netops"), Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.Equal(driver.Platform.Terminal.TermType, request.TerminalType);
		Assert.Equal(driver.Platform.Terminal.PtyColumns, request.TerminalColumns);
		Assert.Equal(driver.Platform.Terminal.PtyRows, request.TerminalRows);
		Assert.All(ssh.Transports.Single().Writes, static write => Assert.True(string.IsNullOrWhiteSpace(write), "The open of a RouterOS session writes only Enter keys."));
	}

	/// <summary>
	/// Verifies that the options are for the terminal alone: a connection that opens no shell (the channel of a file transfer) is made with the user name as it was configured.
	/// </summary>
	[Fact]
	public async Task ConnectFileChannelAsync_ForRouterOs_SendsTheUserNameAsConfigured()
	{
		// Arrange
		RecordingSshFactory ssh = new(_time);
		DeviceSessionFactory factory = new([ssh]);

		// Act
		await using DeviceFileConnection connection = await factory.ConnectFileChannelAsync(TestSessions.Options("mikrotik_routeros", _time, username: "netops"), Ct);

		// Assert
		DeviceTransportRequest request = Assert.Single(ssh.Requests);
		Assert.NotNull(connection);
		Assert.False(request.OpenShell);
		Assert.Equal("netops", request.Username);
	}

	/// <summary>An SSH transport factory that records the request and serves a scripted RouterOS device for a RouterOS device type and a scripted Linux host for any other.</summary>
	/// <param name="time">The fake clock.</param>
	private sealed class RecordingSshFactory(ManualTimeProvider time) : IDeviceTransportFactory
	{
		private readonly List<DeviceTransportRequest> _requests = [];

		private readonly List<ScriptedDeviceTransport> _transports = [];

		/// <inheritdoc/>
		public string Name => TestProtocols.SSH;

		/// <summary>Gets the requests, in order.</summary>
		public IReadOnlyList<DeviceTransportRequest> Requests => _requests;

		/// <summary>Gets the transports that were served, in order.</summary>
		public IReadOnlyList<ScriptedDeviceTransport> Transports => _transports;

		/// <inheritdoc/>
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session that receives the transport owns and disposes it.")]
		public ValueTask<IDeviceTransport> CreateAsync(DeviceTransportRequest request, CancellationToken cancellationToken = default)
		{
			ArgumentNullException.ThrowIfNull(request);

			_requests.Add(request);
			ScriptedDeviceTransport transport = request.DeviceType.StartsWith("mikrotik", StringComparison.Ordinal)
				? new MikroTikScript("CHR", request.Username?.Split('+')[0] ?? "admin").Attach(time)
				: new LinuxShellScript().Attach(time);
			_transports.Add(transport);
			return ValueTask.FromResult<IDeviceTransport>(transport);
		}
	}
}
