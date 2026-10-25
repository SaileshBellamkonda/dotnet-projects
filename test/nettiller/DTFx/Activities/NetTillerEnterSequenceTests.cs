// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.DTFx.Activities.Internal;

namespace GoldBull.NetTiller.DTFx.Activities;

/// <summary>
/// Tests of the Enter sequence of a request: that the policy puts it on the target the client gets only when it differs from what the credential domain already gives the device type, refuses it while overrides are disabled,
/// refuses a text that is not valid, and that each kind of activity passes it on to the client, which gives it to the session.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerEnterSequenceTests
{
	private const string REFUSED_VALUE = "zz-never-repeated";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceConnectionOverrideV2 Enter(string? value, string? host = null) => new(host) { EnterSequence = value };

	private static DeviceTarget Resolve(DeviceConnectionOverrideV2? connection, NetTillerActivityOptions options, NetTillerOptions core) =>
		NetTillerRequestPolicy.ResolveTarget(connection, options, core, TestHarness.Endpoints(core));

	private static DurableTaskFailureException Failure(Action action)
	{
		DurableTaskFailureException exception = Assert.Throws<DurableTaskFailureException>(action);
		Assert.StartsWith($"[NT:{DeviceErrorCodes.UNSUPPORTED}]", exception.Message, StringComparison.Ordinal);
		return exception;
	}

	private static CommandResult Result(string command) => new() { Command = command, Output = "ok", Prompt = "r1#", Duration = TimeSpan.FromMilliseconds(10) };

	/// <summary>
	/// Verifies that a request without a sequence leaves the target without one, so the credential domain and the driver decide.
	/// </summary>
	[Fact]
	public void ResolveTarget_WithoutAnEnterSequence_LeavesItToTheCore()
	{
		// Act
		DeviceTarget target = Resolve(new DeviceConnectionOverrideV2("sw2.example.net"), TestHarness.ActivityOptions(), TestHarness.CoreOptions());

		// Assert
		Assert.Null(target.EnterSequence);
	}

	/// <summary>
	/// Verifies that, with overrides allowed, a sequence that is a name or the characters is put on the target as the characters.
	/// </summary>
	/// <param name="value">The sequence of the request.</param>
	/// <param name="expected">The characters on the target.</param>
	[Theory]
	[InlineData("CR", "\r")]
	[InlineData("lf", "\n")]
	[InlineData("crlf", "\r\n")]
	[InlineData("\r", "\r")]
	public void ResolveTarget_WithAnAllowedEnterSequence_PutsTheCharactersOnTheTarget(string value, string expected)
	{
		// Act
		DeviceTarget target = Resolve(Enter(value), TestHarness.ActivityOptions(), TestHarness.CoreOptions());

		// Assert
		Assert.Equal(expected, target.EnterSequence);
		Assert.Equal(TestHarness.HOST, target.Host);
	}

	/// <summary>
	/// Verifies that, with overrides disabled, a sequence that differs from the configuration is refused with a text that names what differs and not the value, also together with another field.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverridesDisabled_WithADifferentEnterSequence_IsRefusedWithoutQuotingIt()
	{
		// Arrange
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerOptions core = TestHarness.CoreOptions(static o => o.EnterSequence = "CR");

		// Act
		DurableTaskFailureException only = Failure(() => Resolve(Enter("CRLF"), options, core));
		DurableTaskFailureException withHost = Failure(() => Resolve(Enter("CRLF", host: "sw2.example.net"), options, core));

		// Assert
		Assert.Contains("a different Enter sequence than the configured target", only.Message, StringComparison.Ordinal);
		Assert.Contains("a different host and Enter sequence than the configured target", withHost.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("CRLF", only.Message + withHost.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that, with overrides disabled, a sequence equal to what the configuration gives the device type is not an override: the setting of the domain, or the entry of its map for the device type, which wins over it.
	/// </summary>
	[Fact]
	public void ResolveTarget_OverridesDisabled_WithTheConfiguredEnterSequence_IsAcceptedAndLeftToTheCore()
	{
		// Arrange
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = false);
		NetTillerOptions domain = TestHarness.CoreOptions(static o => o.EnterSequence = "CR");
		NetTillerOptions mapped = TestHarness.CoreOptions(static o =>
		{
			o.EnterSequence = "CR";
			o.EnterSequences["cisco_ios"] = "LF";
		});

		// Act
		DeviceTarget fromDomain = Resolve(Enter("\r"), options, domain);
		DeviceTarget fromDomainByName = Resolve(Enter("cr"), options, domain);
		DeviceTarget fromMap = Resolve(Enter("\n"), options, mapped);
		DurableTaskFailureException againstMap = Failure(() => Resolve(Enter("CR"), options, mapped));

		// Assert
		Assert.Null(fromDomain.EnterSequence);
		Assert.Null(fromDomainByName.EnterSequence);
		Assert.Null(fromMap.EnterSequence);
		Assert.Contains("Enter sequence", againstMap.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a text that is not valid is refused as unsupported, whether overrides are allowed or not, and that the failure does not repeat it.
	/// </summary>
	/// <param name="allowed">Whether overrides are allowed.</param>
	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public void ResolveTarget_WithAnInvalidEnterSequence_IsRefused(bool allowed)
	{
		// Arrange
		NetTillerActivityOptions options = TestHarness.ActivityOptions(o => o.AllowRequestConnectionOverride = allowed);

		// Act
		DurableTaskFailureException failure = Failure(() => Resolve(Enter(REFUSED_VALUE), options, TestHarness.CoreOptions()));

		// Assert
		Assert.DoesNotContain(REFUSED_VALUE, failure.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that the rule of the contract, which the contracts hold without a reference to the core, accepts the same texts as the rule of the core.
	/// </summary>
	/// <param name="value">The text.</param>
	[Theory]
	[InlineData("CR")]
	[InlineData("lf")]
	[InlineData(" CRLF ")]
	[InlineData("\r")]
	[InlineData("\n\r")]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("\r\n\r")]
	[InlineData("\\r")]
	[InlineData("LFCR")]
	[InlineData("CR LF")]
	[InlineData("x")]
	public void TheRuleOfTheContract_IsTheRuleOfTheCore(string value)
	{
		// Act and assert
		Assert.Equal(EnterSequenceText.TryParse(value, out _, out _), DeviceRequestValidation.IsEnterSequence(value));
	}

	/// <summary>
	/// Verifies that the sequence of a command request reaches the target of the call to the client.
	/// </summary>
	[Fact]
	public async Task SendCommandV2Async_WithAnEnterSequence_PutsItOnTheTargetOfTheClient()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnSendCommand = (_, command, _) => Task.FromResult(Result(command)) };
		NetTillerCommandActivities activities = TestHarness.Commands(client);

		// Act
		_ = await activities.SendCommandV2Async(new DeviceCommandRequestV2("show version", Enter("CR"))).ConfigureAwait(true);

		// Assert
		Assert.Equal("\r", Assert.Single(client.Commands).Target.EnterSequence);
	}

	/// <summary>
	/// Verifies that the sequence of a probe, a detection, a configuration read and a configuration send reaches the target of the call to the client.
	/// </summary>
	[Fact]
	public async Task EveryKindOfRequest_WithAnEnterSequence_PutsItOnTheTargetOfTheClient()
	{
		// Arrange
		FakeNetTillerClient client = new() { OnGetConfig = (_, _) => Task.FromResult("hostname r1\r\nend\r\n") };
		NetTillerCommandActivities commands = TestHarness.Commands(client);
		NetTillerConfigActivities configs = TestHarness.Configs(client);

		// Act
		_ = await commands.TestConnectionV2Async(new DeviceProbeRequestV2(Enter("LF"))).ConfigureAwait(true);
		_ = await commands.DetectDeviceTypeV2Async(new DeviceDetectRequestV2(Enter("CRLF"))).ConfigureAwait(true);
		_ = await configs.GetConfigV2Async(new DeviceGetConfigRequestV2(Enter("CR"))).ConfigureAwait(true);
		_ = await configs.SendConfigV2Async(new DeviceConfigRequestV2(["hostname r2"], Enter("LF"))).ConfigureAwait(true);

		// Assert
		Assert.Equal("\n", Assert.Single(client.Probes).EnterSequence);
		Assert.Equal("\r\n", Assert.Single(client.Detections).EnterSequence);
		Assert.Equal("\r", Assert.Single(client.ConfigReads).Target.EnterSequence);
		Assert.Equal("\n", Assert.Single(client.Configs).Target.EnterSequence);
	}
}
