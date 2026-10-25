// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Unit tests of <see cref="DeviceConfigOptions.DiscardCandidateOnError"/> in <see cref="NetTillerConfigActivities"/>: what is refused before a session is opened
/// (the options that cannot work together, a device type that cannot discard its candidate), and that the flag, and only the flag, reaches Core. What a rejection
/// leaves on the device, and the rollback that follows, is tested with the rollback (<see cref="NetTillerConfigRollbackTests"/>).
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class NetTillerDiscardCandidateTests
{
	private const string PATTERN = "^error";

	private static readonly string[] _lines = ["set a", "set b"];

	private static NetTillerConfigActivities Configs(FakeNetTillerClient client, string deviceType)
		=> TestHarness.Configs(client, coreOptions: TestHarness.CoreOptions(o => o.DeviceType = deviceType));

	private static async Task<DurableTaskFailureException> ThrowsFailureAsync(Func<Task> action)
		=> await Assert.ThrowsAsync<DurableTaskFailureException>(action).ConfigureAwait(true);

	#region Options that cannot work together are refused before a session is opened

	/// <summary>
	/// Verifies that the option is refused, with <c>[NT:Unsupported]</c> (non-retriable) and a message that names options only, when it is set without a commit,
	/// with the configuration mode left on purpose, or without an error pattern (the request's: the worker does not fall back to a default pattern of the driver, so a rejected line would never be detected),
	/// and that nothing is sent for it.
	/// </summary>
	/// <param name="flags">The flags of the request.</param>
	/// <param name="errorPattern">The error pattern of the request.</param>
	/// <param name="expectedMessage">The expected message.</param>
	[Theory]
	[InlineData(DeviceConfigOptions.DiscardCandidateOnError, PATTERN, "The DiscardCandidateOnError option requires the CommitAfter option: without a commit the lines are meant to stay in the candidate configuration, and a discard would remove them.")]
	[InlineData(DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.CommitAfter | DeviceConfigOptions.StayInConfigMode, PATTERN, "The DiscardCandidateOnError option cannot be combined with the StayInConfigMode option: staying in configuration mode keeps the lines in the candidate on purpose.")]
	[InlineData(DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.CommitAfter, null, "The DiscardCandidateOnError option requires an ErrorPattern: a rejected line is detected only through it, and this worker does not fall back to a default pattern of the driver for a discard, so without a pattern nothing would ever be discarded.")]
	[InlineData(DeviceConfigOptions.DiscardCandidateOnError | DeviceConfigOptions.CommitAfter, "", "The DiscardCandidateOnError option requires an ErrorPattern: a rejected line is detected only through it, and this worker does not fall back to a default pattern of the driver for a discard, so without a pattern nothing would ever be discarded.")]
	public async Task SendConfigV2Async_DiscardWithOptionsThatCannotWork_IsRefusedBeforeASessionOpens(DeviceConfigOptions flags, string? errorPattern, string expectedMessage)
	{
		// Arrange
		FakeNetTillerClient client = new();
		NetTillerConfigActivities activities = Configs(client, "juniper_junos");

		// Act
		DurableTaskFailureException failure = await ThrowsFailureAsync(() => activities.SendConfigV2Async(new DeviceConfigRequestV2(_lines) { Options = flags, ErrorPattern = errorPattern })).ConfigureAwait(true);

		// Assert
		Assert.Equal("[NT:Unsupported] " + expectedMessage, failure.Message);
		Assert.True(NetTillerFailure.IsNonRetriable(failure));
		Assert.Empty(client.Configs);
	}

	#endregion

	#region The flag reaches Core, and only the flag

	/// <summary>
	/// Verifies that a supported request passes the flag to Core with its commit and its error pattern, that a request without the flag does not turn it on, and that
	/// a request with the flag sends no rollback line, and one without it commits its rollback lines with automatic rollback off.
	/// </summary>
	/// <param name="deviceType">The device type.</param>
	/// <param name="discardRequested">Whether the request sets the flag.</param>
	[Theory]
	[InlineData("juniper_junos", true)]
	[InlineData("paloalto_panos", true)]
	[InlineData("juniper_junos", false)]
	public async Task SendConfigV2Async_OnAPlatformThatCanDiscard_PassesTheFlagToCoreAndRollsBackOnlyWithoutIt(string deviceType, bool discardRequested)
	{
		// Arrange
		string[] rollback = ["delete a"];
		int call = 0;
		FakeNetTillerClient client = new()
		{
			OnSendConfig = (_, _, _) => ++call == 1
				? throw new DeviceConfigException("x") { Command = "set b", LineIndex = 1, RetainedLineCount = 1 }
				: Task.FromResult(new ConfigResult { Output = "ok" }),
			LinesSentFor = static (number, lines) => number == 1 ? 2 : lines.Count,
		};
		NetTillerConfigActivities activities = Configs(client, deviceType);

		// Act
		_ = await activities.SendConfigV2Async(new DeviceConfigRequestV2(_lines)
		{
			Options = DeviceConfigOptions.CommitAfter | (discardRequested ? DeviceConfigOptions.DiscardCandidateOnError : DeviceConfigOptions.None),
			ErrorPattern = PATTERN,
			RollbackCommands = rollback,
		}).ConfigureAwait(true);

		// Assert
		ConfigOptions sent = client.Configs[0].Options!;
		Assert.Equal(discardRequested, sent.DiscardCandidateOnError);
		Assert.False(sent.AutomaticRollback);
		Assert.True(sent.CommitAfter);
		Assert.Equal(PATTERN, sent.ErrorPattern);
		if (discardRequested)
		{
			_ = Assert.Single(client.Configs);
			return;
		}

		Assert.Equal(2, client.Configs.Count);
		Assert.Equal(rollback, client.Configs[1].Lines);
		Assert.False(client.Configs[1].Options!.DiscardCandidateOnError);
		Assert.False(client.Configs[1].Options!.AutomaticRollback);
		Assert.True(client.Configs[1].Options!.CommitAfter);
	}

	#endregion
}
