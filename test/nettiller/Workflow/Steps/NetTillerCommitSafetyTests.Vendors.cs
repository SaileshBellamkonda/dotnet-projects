// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Workflow.Steps;

/// <summary>
/// A push against the drivers of the vendor families (cisco_xr, juniper_junos, nokia_srl, paloalto_panos, vyos, huawei_vrpv8) and the commit-safety guard of the driver base.
/// </summary>
public sealed partial class NetTillerCommitSafetyTests
{
	/// <summary>
	/// Verifies that a push that would be lost or left pending on a commit-model platform is rejected with <c>ConfigRejected</c>
	/// before anything is sent: no guard command, no configuration, no rollback, and the failure is non-retriable.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("juniper_junos")]
	[InlineData("paloalto_panos")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task SendConfigV2Async_WithoutCommitOnACommitModelPlatform_IsRejectedBeforeAnythingIsSent(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, deviceType);
		DeviceConfigRequestV2 request = new(_lines)
		{
			Guard = new DeviceConfigGuardV2("show run interface Gi0/1", SkipIfMatches: "description uplink"),
			RollbackCommands = ["interface Gi0/1", "no description"],
		};

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Commands);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies when the session is asked, by a dry run of the send with the save, whether the save could follow: only for a send that commits and requires it. The lines themselves are then sent as before.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="options">The options of the send.</param>
	/// <param name="required">Whether the send requires that a save can follow.</param>
	/// <param name="sends">How many sends the session sees.</param>
	[Theory]
	[InlineData("cisco_xr", DeviceConfigOptions.CommitAfter, true, 2)]
	[InlineData("vyos", DeviceConfigOptions.CommitAfter, true, 2)]
	[InlineData("vyos", DeviceConfigOptions.CommitAfter | DeviceConfigOptions.StayInConfigMode, true, 2)]
	[InlineData("cisco_xr", DeviceConfigOptions.CommitAfter, false, 1)]
	[InlineData("cisco_ios", DeviceConfigOptions.None, true, 1)]
	[InlineData("linux", DeviceConfigOptions.NoDefaultErrorPattern, true, 1)]
	public async Task SendConfigV2Async_AsksTheSessionOnlyForACommittingSendThatRequiresASave(string deviceType, DeviceConfigOptions options, bool required, int sends)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, deviceType);

		// Act
		_ = await steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = options, RequireSaveSupport = required }, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.Equal(sends, client.Configs.Count);
		Assert.False(client.Configs[^1].Options!.DryRun);
		Assert.False(client.Configs[^1].Options!.SaveAfter);
		Assert.Equal(!options.HasFlag(DeviceConfigOptions.StayInConfigMode), client.Configs[^1].Options!.ExitConfigMode);
		Assert.All(client.Configs.SkipLast(1), static call =>
		{
			Assert.True(call.Options!.DryRun);
			Assert.True(call.Options.SaveAfter);
			Assert.True(call.Options.ExitConfigMode);
			Assert.Equal(_lines, call.Lines);
		});
	}

	/// <summary>
	/// Verifies the two wordings: discarded on a session-scoped candidate, pending on a shared one.
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	/// <param name="fragment">The wording that identifies the platform family.</param>
	[Theory]
	[InlineData("cisco_xr", "discards uncommitted changes")]
	[InlineData("vyos", "discards uncommitted changes")]
	[InlineData("nokia_srl", "discards uncommitted changes")]
	[InlineData("juniper_junos", "stays pending in the shared candidate")]
	[InlineData("paloalto_panos", "stays pending in the shared candidate")]
	public async Task SendConfigV2Async_WithoutCommit_ExplainsWhatWouldHappen(string deviceType, string fragment)
	{
		// Arrange
		NetTillerConfigSteps steps = Configs(new FakeNetTillerClient(), deviceType);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.Contains(fragment, failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that staying in configuration mode without a commit stays allowed on a shared candidate (deliberate staging) and is
	/// rejected on a session-scoped one, where the step's session would drop the change.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_StayInConfigMode_IsAllowedOnlyOnASharedCandidate()
	{
		// Arrange
		FakeNetTillerClient junosClient = new();
		FakeNetTillerClient xrClient = new();
		DeviceConfigRequestV2 request = new(_lines) { Options = DeviceConfigOptions.StayInConfigMode };

		// Act
		DeviceConfigResultV2 junos = await Configs(junosClient, "juniper_junos").SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException xr = await ThrowsFailureAsync(() => Configs(xrClient, "cisco_xr").SendConfigV2Async(request, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(junos.Applied);
		Assert.False(Assert.Single(junosClient.Configs).Options!.ExitConfigMode);
		Assert.StartsWith("[NT:ConfigRejected] ", xr.Message, StringComparison.Ordinal);
		Assert.Empty(xrClient.Configs);
	}

	/// <summary>
	/// Verifies that a save without a commit is rejected where the save would leave the change out, and that a save on a platform
	/// without a save command is <c>Unsupported</c> up front rather than a failure after the commit.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_WithSave_IsGuardedPerThePlatform()
	{
		// Arrange
		FakeNetTillerClient vyosClient = new();
		FakeNetTillerClient xrClient = new();

		// Act
		StepFailureException vyos = await ThrowsFailureAsync(() => Configs(vyosClient, "vyos").SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SaveAfter }, TestContext.Current.CancellationToken)).ConfigureAwait(true);
		StepFailureException xr = await ThrowsFailureAsync(() => Configs(xrClient, "cisco_xr").SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = DeviceConfigOptions.SaveAfter | DeviceConfigOptions.CommitAfter }, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] ", vyos.Message, StringComparison.Ordinal);
		Assert.StartsWith("[NT:Unsupported] ", xr.Message, StringComparison.Ordinal);
		Assert.Empty(vyosClient.Configs);
		Assert.Empty(xrClient.Configs);
	}

	/// <summary>
	/// Verifies that on Nokia SR Linux a push with a commit and no comment is sent with the commit timeout, and that a commit comment is refused before anything is sent: the
	/// comment syntax of its commit is not verified against a device, so the driver's pre-flight reports <c>Unsupported</c> (non-retriable) instead of dropping the comment.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_OnNokiaSrl_SendsACommitWithoutACommentAndRefusesAComment()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendConfig = (_, _, _) => Task.FromResult(new ConfigResult { Output = "ok", Committed = true }) };
		FakeNetTillerClient refusedClient = new();

		// Act
		DeviceConfigResultV2 result = await Configs(client, "nokia_srl").SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter,
			CommitTimeout = TimeSpan.FromMinutes(5),
		}, TestContext.Current.CancellationToken).ConfigureAwait(true);
		StepFailureException refused = await ThrowsFailureAsync(() => Configs(refusedClient, "nokia_srl").SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter,
			CommitComment = "change 4711",
		}, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.True(result.Applied);
		Assert.True(result.Committed);
		ConfigOptions options = Assert.Single(client.Configs).Options!;
		Assert.True(options.CommitAfter);
		Assert.Null(options.CommitComment);
		Assert.Equal(TimeSpan.FromMinutes(5), options.CommitTimeout);
		Assert.StartsWith("[NT:Unsupported] ", refused.Message, StringComparison.Ordinal);
		Assert.Contains("commit comment", refused.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(refused));
		Assert.Empty(refusedClient.Configs);
	}

	/// <summary>
	/// Verifies that the step uses the registry it is given, so a custom driver registered with the Core client is judged by its own commit model.
	/// </summary>
	[Fact]
	public async Task SendConfigV2Async_UsesTheRegistryItIsGiven()
	{
		// Arrange
		DeviceDriverRegistry registry = TestRegistries.Build(static drivers => drivers.AddAlias("custom_commit_box", "cisco_xr"));
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = new(client, new ClientDeviceRunner(client), TestHarness.Executor(coreOptions: TestHarness.CoreOptions(o => o.DeviceType = "custom_commit_box"), registry: registry));

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.SendConfigV2Async(new DeviceConfigRequestV2(_lines), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:ConfigRejected] ", failure.Message, StringComparison.Ordinal);
		Assert.Empty(client.Configs);
	}

	/// <summary>
	/// Verifies that on a commit-model platform a rollback is never reported as done: its lines are sent (they clean a candidate that a
	/// rejected line left behind) but were not committed, so the result says the rollback is not in effect and why. The rollback runs uncommitted when the lines may be live
	/// (a commit line among the lines of a platform whose private candidate is discarded: IOS-XR here); a private candidate with no commit line is discarded instead, so there
	/// is nothing to roll back (see the rollback tests).
	/// </summary>
	/// <param name="deviceType">The commit-model device type.</param>
	/// <param name="commitLineAmongTheLines">Whether the push has a commit line of its own before the rejected line.</param>
	[Theory]
	[InlineData("cisco_xr", true)]
	public async Task SendConfigV2Async_RollbackOnACommitModelPlatform_IsNotReportedAsRolledBack(string deviceType, bool commitLineAmongTheLines)
	{
		// Arrange
		string[] lines = commitLineAmongTheLines ? ["interface Gi0/1", "commit", "description uplink"] : _lines;
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceConfigException("rejected") { Command = "bogus", MatchedError = "% Invalid input" }
				: Task.FromResult(new ConfigResult { Output = "ok" }),
		};
		NetTillerConfigSteps steps = Configs(client, deviceType);
		DeviceConfigRequestV2 request = new(lines) { Options = DeviceConfigOptions.CommitAfter, RollbackCommands = ["no description"] };

		// Act
		DeviceConfigResultV2 result = await steps.SendConfigV2Async(request, TestContext.Current.CancellationToken).ConfigureAwait(true);

		// Assert
		Assert.True(result.ErrorDetected);
		Assert.False(result.RolledBack);
		Assert.Contains("not committed", result.RollbackError, StringComparison.Ordinal);
		Assert.Contains(deviceType, result.RollbackError, StringComparison.Ordinal);
		Assert.Equal(2, client.Configs.Count);
		Assert.Equal(["no description"], client.Configs[1].Lines);
		ConfigOptions rollback = client.Configs[1].Options!;
		Assert.False(rollback.CommitAfter);
	}

	/// <summary>
	/// Verifies that a standalone commit is rejected as <c>Unsupported</c>, with guidance to use the push with a commit, on the
	/// platforms whose uncommitted configuration belongs to the session, and that nothing is sent.
	/// </summary>
	/// <param name="deviceType">The session-scoped device type.</param>
	[Theory]
	[InlineData("cisco_xr")]
	[InlineData("vyos")]
	[InlineData("huawei_vrpv8")]
	[InlineData("nokia_srl")]
	public async Task CommitConfigV2Async_OnASessionScopedCandidate_IsUnsupportedWithGuidance(string deviceType)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigSteps steps = Configs(client, deviceType);

		// Act
		StepFailureException failure = await ThrowsFailureAsync(() => steps.CommitConfigV2Async(new DeviceConfigCommitRequestV2(), TestContext.Current.CancellationToken)).ConfigureAwait(true);

		// Assert
		Assert.StartsWith("[NT:Unsupported] ", failure.Message, StringComparison.Ordinal);
		Assert.Contains("Config/Send", failure.Message, StringComparison.Ordinal);
		Assert.Contains("CommitAfter", failure.Message, StringComparison.Ordinal);
		Assert.Contains(deviceType, failure.Message, StringComparison.Ordinal);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
	}
}
