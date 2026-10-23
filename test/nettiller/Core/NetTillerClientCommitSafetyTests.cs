// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of the commit-model safety of <see cref="NetTillerClient.SendConfigAsync"/> over scripted devices: a change that would be
/// lost or left pending is rejected before anything is opened, deliberate staging, committing, and saving still work, and a
/// commit that is not confirmed is reported as an unknown outcome.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerClientCommitSafetyTests : IDisposable
{
	private const string HOST = ClientRig.HOST;

	private static readonly string[] _lines = ["set system ntp server 10.0.0.1"];

	private readonly ManualTimeProvider _time = new();


	private readonly List<IDisposable> _disposables = [];

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		foreach (IDisposable disposable in _disposables)
		{
			disposable.Dispose();
		}
	}

	private sealed record Harness(ClientRig Rig, FakeDeviceSessionFactory Factory, RecordingCredentialProvider Credentials)
	{
		public NetTillerClient Client => Rig.Client;

		public int TrackedDeviceCount => Rig.InProcess!.TrackedKeyCount;
	}

	private Harness CreateHarness(string deviceType, Func<DeviceConnectionOptions, ScriptedDeviceTransport> transportFactory)
	{
		FakeDeviceSessionFactory factory = new(transportFactory);
		RecordingCredentialProvider credentials = new(null);
		ClientRig rig = new(options => options.DeviceType = deviceType, credentials, sessions: factory, time: _time);
		_disposables.Add(rig);
		return new Harness(rig, factory, credentials);
	}

	private Harness HarnessFor(string deviceType, out Func<IReadOnlyList<string>> commits)
	{
		switch (deviceType)
		{
			case "cisco_xr":
				XrScript xr = new();
				commits = () => xr.Commits;
				return CreateHarness(deviceType, _ => xr.Attach(_time));
			case "juniper_junos":
				JunosScript junos = new();
				commits = () => junos.Commits;
				return CreateHarness(deviceType, _ => junos.Attach(_time));
			case "paloalto_panos":
				PanosScript panos = new();
				commits = () => panos.Commits;
				return CreateHarness(deviceType, _ => panos.Attach(_time));
			case "vyos":
				VyosScript vyos = new();
				commits = () => vyos.Commits;
				return CreateHarness(deviceType, _ => vyos.Attach(_time));
			case "huawei_vrpv8":
				HuaweiScript huawei = new(vrpv8: true);
				commits = () => huawei.Commits;
				return CreateHarness(deviceType, _ => huawei.Attach(_time));
			case "nokia_srl":
				NokiaSrlScript srl = new();
				commits = () => srl.Commits;
				return CreateHarness(deviceType, _ => srl.Attach(_time));
			default:
				throw new ArgumentOutOfRangeException(nameof(deviceType), deviceType, "Not a commit-capable device type that is registered.");
		}
	}

	private Harness NoDeviceHarness(string deviceType) => CreateHarness(deviceType, _ => new ScriptedDeviceTransport(_time));

	#region Rejection before the device is touched

	/// <summary>
	/// Verifies that a one-shot send with the default options is rejected on a commit-model platform before the credential
	/// provider is asked, a slot is taken, or a connection is opened, so nothing reaches the device.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WithLinesAndNoCommit_IsRejectedBeforeAnythingIsOpened(string deviceType)
	{
		// Arrange
		Harness h = HarnessFor(deviceType, out Func<IReadOnlyList<string>> commits);

		// Act
		DeviceConfigException failure = await Assert.ThrowsAsync<DeviceConfigException>(() => h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, cancellationToken: Ct));

		// Assert
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Factory.Transports);
		Assert.Empty(h.Credentials.Requests);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Empty(commits());
		Assert.Empty(h.Rig.Observation.Of("nettiller.session.connect.attempts"));
	}

	/// <summary>
	/// Verifies that saving without a commit is rejected too (the save would persist the running configuration without the change),
	/// and that a platform without a save command is refused as unsupported instead of committing and then failing.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithLinesAndSaveButNoCommit_IsRejectedBeforeConnecting()
	{
		// Arrange
		Harness vyos = HarnessFor("vyos", out _);
		Harness xr = HarnessFor("cisco_xr", out _);
		Harness junos = HarnessFor("juniper_junos", out _);

		// Act
		await Assert.ThrowsAsync<DeviceConfigException>(() => vyos.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { SaveAfter = true }, Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => xr.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { SaveAfter = true, CommitAfter = true }, Ct));
		await Assert.ThrowsAsync<DeviceUnsupportedException>(() => junos.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { SaveAfter = true, CommitAfter = true }, Ct));

		// Assert
		Assert.Empty(vyos.Factory.Connections);
		Assert.Empty(xr.Factory.Connections);
		Assert.Empty(junos.Factory.Connections);
	}

	/// <summary>
	/// Verifies that a commit-only call (no lines) on a platform whose uncommitted configuration is session-scoped is refused as
	/// unsupported before connecting: a new session has nothing to commit.
	/// </summary>
	/// <param name="deviceType">The session-scoped device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_CommitOnlyOnASessionScopedCandidate_IsUnsupportedBeforeConnecting(string deviceType)
	{
		// Arrange
		Harness h = HarnessFor(deviceType, out Func<IReadOnlyList<string>> commits);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Contains("commits nothing", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Credentials.Requests);
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that a commit request for a platform without a commit model (a commit-only call or a push) is refused as unsupported before the credential provider
	/// is asked, a slot is taken, or a connection is opened.
	/// </summary>
	/// <param name="deviceType">The device type without a commit model.</param>
	/// <param name="lineCount">The number of configuration lines (0 = a commit-only call).</param>
	[Theory]
	[InlineData("cisco_ios", 0)]
	[InlineData("cisco_ios", 1)]
	[InlineData("linux", 0)]
	public async Task SendConfigAsync_CommitOnAPlatformWithoutACommitModel_IsUnsupportedBeforeConnecting(string deviceType, int lineCount)
	{
		// Arrange
		Harness h = NoDeviceHarness(deviceType);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendConfigAsync(new DeviceTarget(HOST), lineCount == 0 ? [] : _lines, new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal($"Device type '{deviceType}' does not support commit.", failure.Message);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Factory.Transports);
		Assert.Empty(h.Credentials.Requests);
		Assert.Equal(0, h.TrackedDeviceCount);
	}

	/// <summary>
	/// Verifies that a commit comment the platform refuses is rejected before the credential provider is asked, a slot is taken, or a connection is
	/// opened, so that no line is silently discarded when the session ends.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	/// <param name="comment">A comment the platform refuses.</param>
	[Theory]
	[InlineData("cisco_xr", "CHG-42\nno commit")]
	[InlineData("juniper_junos", "CHG \"42\"")]
	[InlineData("paloalto_panos", "CHG \"42\"")]
	[InlineData("vyos", "CHG $42")]
	[InlineData("huawei_vrpv8", "CHG \\42")]
	[InlineData("nokia_srl", "CHG 42")]
	public async Task SendConfigAsync_WithAnUnusableCommitComment_IsRejectedBeforeAnythingIsOpened(string deviceType, string comment)
	{
		// Arrange
		Harness h = HarnessFor(deviceType, out Func<IReadOnlyList<string>> commits);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { CommitAfter = true, CommitComment = comment }, Ct));

		// Assert
		Assert.Contains("commit comment", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("CHG", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Factory.Transports);
		Assert.Empty(h.Credentials.Requests);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that a line that holds a line break (or another control character) is refused with an <see cref="ArgumentException"/> before the credential
	/// provider is asked, a slot is taken, or a connection is opened, so no line of the request reaches the device, including the lines before the bad one.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	[Theory]
	[InlineData("juniper_junos")]
	[InlineData("cisco_xr")]
	[InlineData("vyos")]
	[InlineData("nokia_srl")]
	public async Task SendConfigAsync_WithALineThatHoldsALineBreak_IsRejectedBeforeAnythingIsOpened(string deviceType)
	{
		// Arrange
		Harness h = HarnessFor(deviceType, out Func<IReadOnlyList<string>> commits);

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), [.. _lines, "set system host-name x\nload override /etc/passwd"], new ConfigOptions { CommitAfter = true }, Ct));

		// Assert
		Assert.Equal("commands", failure.ParamName);
		Assert.Contains("number 2", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("passwd", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Factory.Transports);
		Assert.Empty(h.Credentials.Requests);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that the check does not depend on the device type being known: a request for an unknown device type is refused for its input, not after a
	/// connection attempt.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAMalformedLineOnAnUnknownDeviceType_IsRejectedBeforeAnythingIsOpened()
	{
		// Arrange
		Harness h = NoDeviceHarness("no_such_platform");

		// Act
		_ = await Assert.ThrowsAsync<ArgumentException>(() => h.Client.SendConfigAsync(new DeviceTarget(HOST), ["hostname a\nreload"], cancellationToken: Ct));

		// Assert
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Credentials.Requests);
	}

	/// <summary>
	/// Verifies that the command that enters configuration mode is refused before connecting when it holds a line break.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithALineBreakInTheConfigModeCommand_IsRejectedBeforeAnythingIsOpened()
	{
		// Arrange
		Harness h = HarnessFor("juniper_junos", out Func<IReadOnlyList<string>> commits);

		// Act
		ArgumentException failure = await Assert.ThrowsAsync<ArgumentException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { CommitAfter = true, ConfigModeCommand = "configure\nrequest system reboot" }, Ct));

		// Assert
		Assert.Equal("options", failure.ParamName);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that the same check covers a commit-only call (no lines), which commits what is pending and takes the comment along.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_CommitOnlyWithAnUnusableCommitComment_IsRejectedBeforeConnecting()
	{
		// Arrange
		Harness h = HarnessFor("juniper_junos", out Func<IReadOnlyList<string>> commits);

		// Act
		await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { CommitAfter = true, CommitComment = "CHG \"42\"" }, Ct));

		// Assert
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(commits());
	}

	/// <summary>
	/// Verifies that <see cref="ConfigOptions.SaveAfter"/> is refused before connecting on every platform that has no save command, not only on the commit
	/// models: on <c>linux</c>, <c>fortinet</c> and <c>generic</c> the lines would be applied and the send would then fail on the save.
	/// </summary>
	/// <param name="deviceType">A device type without a save command.</param>
	/// <param name="saveOnly">Whether the call has no lines (a save-only call).</param>
	[Theory]
	[InlineData("linux", false)]
	[InlineData("fortinet", false)]
	[InlineData("generic", false)]
	[InlineData("linux", true)]
	[InlineData("fortinet", true)]
	[InlineData("generic", true)]
	public async Task SendConfigAsync_WithSaveAfterOnAPlatformWithoutASaveCommand_IsUnsupportedBeforeConnecting(string deviceType, bool saveOnly)
	{
		// Arrange
		Harness h = NoDeviceHarness(deviceType);
		string[] lines = saveOnly ? [] : ["hostname edge01"];

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), lines, new ConfigOptions { SaveAfter = true }, Ct));

		// Assert
		Assert.Contains("no save command", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Remove SaveAfter", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("hostname edge01", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Factory.Connections);
		Assert.Empty(h.Credentials.Requests);
		Assert.Equal(0, h.TrackedDeviceCount);
	}

	/// <summary>
	/// Verifies that an unregistered device type is not judged by the guard: the connection path still reports it.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WithAnUnknownDeviceType_LeavesTheErrorToTheConnectionPath()
	{
		// Arrange
		Harness h = HarnessFor("cisco_xr", out _);

		// Act
		DeviceUnsupportedException failure = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => h.Client.SendConfigAsync(new DeviceTarget(HOST, DeviceType: "no_such_platform"), _lines, cancellationToken: Ct));

		// Assert
		Assert.Contains("Unsupported device type 'no_such_platform'", failure.Message, StringComparison.Ordinal);
		Assert.Empty(h.Factory.Connections);
	}

	#endregion

	#region What stays allowed

	/// <summary>
	/// Verifies that lines with a commit run and commit on a commit-model platform.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	/// <param name="line">A configuration line the scripted device accepts.</param>
	[Theory]
	[InlineData("cisco_xr", "description uplink")]
	[InlineData("juniper_junos", "set system ntp server 10.0.0.1")]
	[InlineData("paloalto_panos", "set deviceconfig system hostname fw1")]
	[InlineData("vyos", "set system time-zone UTC")]
	[InlineData("huawei_vrpv8", "description uplink")]
	[InlineData("nokia_srl", "set / interface ethernet-1/1 admin-state disable")]
	public async Task SendConfigAsync_WithLinesAndCommitAfter_CommitsOnce(string deviceType, string line)
	{
		// Arrange
		Harness h = HarnessFor(deviceType, out Func<IReadOnlyList<string>> commits);

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [line], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Single(commits());
		Assert.Single(h.Factory.Connections);
		Assert.Equal(0, h.TrackedDeviceCount);
	}

	/// <summary>
	/// Verifies that deliberate staging on a shared candidate (Junos) stays allowed: the change is neither committed nor lost, it stays
	/// pending in the candidate after the one-shot session ends.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_StagingOnJunos_LeavesTheChangePending()
	{
		// Arrange
		JunosScript device = new();
		Harness h = CreateHarness("juniper_junos", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { ExitConfigMode = false }, Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Empty(device.Commits);
		Assert.Contains("set system ntp server 10.0.0.1", device.Pending, StringComparer.Ordinal);
	}

	/// <summary>
	/// Verifies that a commit-only call on a shared candidate (Junos) is valid: it commits what is pending.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_CommitOnlyOnJunos_CommitsThePendingCandidate()
	{
		// Arrange
		JunosScript device = new();
		Harness h = CreateHarness("juniper_junos", _ => device.Attach(_time));
		await h.Client.SendConfigAsync(new DeviceTarget(HOST), _lines, new ConfigOptions { ExitConfigMode = false }, Ct);

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { CommitAfter = true }, Ct);

		// Assert
		Assert.True(result.Committed);
		Assert.Equal(["commit"], device.Commits);
		Assert.Contains("set system ntp server 10.0.0.1", device.Running, StringComparer.Ordinal);
	}

	/// <summary>
	/// Verifies that a save-only call is not guarded on the commit-model platforms that can save: it has no change to lose.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SaveOnlyOnVyos_Saves()
	{
		// Arrange
		VyosScript device = new();
		Harness h = CreateHarness("vyos", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.Empty(device.Commits);
	}

	/// <summary>
	/// Verifies that a save-only call is not guarded on SR Linux either: the save needs no candidate, and a session that only saves stays in running mode.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_SaveOnlyOnNokiaSrl_Saves()
	{
		// Arrange
		NokiaSrlScript device = new();
		Harness h = CreateHarness("nokia_srl", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), [], new ConfigOptions { EnterConfigMode = false, ExitConfigMode = false, SaveAfter = true }, Ct);

		// Assert
		Assert.True(result.Saved);
		Assert.Equal(1, device.SaveCount);
		Assert.Empty(device.Commits);
		Assert.False(device.InConfig);
	}

	/// <summary>
	/// Verifies that platforms without a commit model are not guarded at all: the default options send and leave without any guard.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_OnAPlatformWithoutACommitModel_IsNotGuarded()
	{
		// Arrange
		CiscoIosScript device = new("router", startPrivileged: true);
		Harness h = CreateHarness("cisco_ios", _ => device.Attach(_time));

		// Act
		ConfigResult result = await h.Client.SendConfigAsync(new DeviceTarget(HOST), ["interface Gi0/1", "description uplink"], cancellationToken: Ct);

		// Assert
		Assert.False(result.Committed);
		Assert.Equal(["interface Gi0/1", "description uplink"], device.AppliedConfig);
	}

	#endregion

	#region Commit outcome unknown

	/// <summary>
	/// Verifies that a commit that the device never confirms surfaces from the client as the unknown-outcome exception, records the bounded
	/// <c>commit_unknown</c> outcome, honors the commit timeout, and releases the session and the slot.
	/// </summary>
	[Fact]
	public async Task SendConfigAsync_WhenTheCommitIsNeverConfirmed_ThrowsCommitOutcomeUnknownAndRecordsTheOutcome()
	{
		// Arrange
		XrScript device = new();
		Harness h = CreateHarness("cisco_xr", _ =>
		{
			ScriptedDeviceTransport transport = device.Attach(_time);
			transport.OnRegex("^commit.*", static match => [new ScriptChunk(match.Value + "\r\n")]);
			return transport;
		});
		TimeSpan before = _time.Elapsed;

		// Act
		await Assert.ThrowsAsync<DeviceCommitOutcomeUnknownException>(
			() => h.Client.SendConfigAsync(new DeviceTarget(HOST), ["description uplink"], new ConfigOptions { CommitAfter = true, CommitTimeout = TimeSpan.FromSeconds(40) }, Ct));
		TimeSpan waited = _time.Elapsed - before;

		// Assert
		Assert.True(waited >= TimeSpan.FromSeconds(40) && waited < TimeSpan.FromSeconds(70), $"Waited {waited}.");
		ObservedMeasurement failure = Assert.Single(h.Rig.Observation.Of("nettiller.command.failures"));
		Assert.Equal("commit_unknown", failure.Tags["outcome"]);
		Assert.True(h.Factory.Transports[0].Disposed);
		Assert.Equal(0, h.TrackedDeviceCount);
		Assert.Empty(device.Commits);
	}

	#endregion
}
