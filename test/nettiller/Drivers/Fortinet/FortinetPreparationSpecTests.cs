// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.TestDoubles;

namespace GoldBull.NetTiller.Drivers.Fortinet;

/// <summary>Tests of how a FortiOS session is prepared and closed: the banner, the two probes, the console output mode and its restore.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class FortinetPreparationSpecTests
{
	private static readonly string[] _switchToStandard = ["config system console", "set output standard", "end"];

	private static readonly string[] _restore = ["config system console", "set output more", "end", "exit"];

	private readonly ManualTimeProvider _time = new();

	[Fact]
	public async Task Open_WithPagedOutput_SwitchesToStandardOnce_AndRestoresOnClose()
	{
		FortinetSpecScript device = new(_time);

		await using (DeviceSession session = await device.OpenAsync())
		{
			Assert.Equal(["get system status | grep Virtual", "get system status | grep Version", FortinetSpecScript.SHOW_CONSOLE, .. _switchToStandard], device.Lines);
			Assert.Equal("standard", device.OutputMode);
		}

		Assert.Equal(_restore, device.Lines.Skip(6));
		Assert.Equal("more", device.OutputMode);
	}

	[Fact]
	public async Task Open_WithStandardOutput_LeavesItAlone()
	{
		FortinetSpecScript device = new(_time) { OutputMode = "standard" };

		await using (DeviceSession session = await device.OpenAsync())
		{
		}

		Assert.Equal(["get system status | grep Virtual", "get system status | grep Version", FortinetSpecScript.SHOW_CONSOLE, "exit"], device.Lines);
	}

	[Theory]
	[InlineData("v6.0.0")]
	[InlineData("v6.4.9")]
	[InlineData("v7.0.1")]
	[InlineData("v7.2.0")]
	[InlineData("v7.6.3")]
	[InlineData("v8.0.3")]
	[InlineData("v6.4.9 (upgraded from v7.0.0)")]
	public async Task Open_OfASupportedRelease_ReadsTheConsoleConfiguration(string release)
	{
		FortinetSpecScript device = new(_time) { ReleaseRows = $"Version: FortiGate-60F {release},build1517\r\n", OutputMode = "standard" };

		await using DeviceSession session = await device.OpenAsync();

		Assert.Equal(FortinetSpecScript.SHOW_CONSOLE, device.Lines[2]);
		Assert.DoesNotContain("get system console", device.Lines);
	}

	[Theory]
	[InlineData("Version: FortiGate-60F v9.0.0,build1\r\n")]
	[InlineData("Version: FortiGate-60F v4.3.0,build1\r\n")]
	[InlineData("Version: FortiGate-60F v5.6.14,build1\r\n")]
	[InlineData("Version: FortiGate-60F v6.4.9 (upgraded from v5.6.0)\r\n")]
	[InlineData("Version: FortiGate-60F v10.0.0,build1\r\n")]
	[InlineData("Version: FortiGate-60F v7,build1\r\n")]
	[InlineData("Version: FortiGate-60F v7.0.0 v9.0.0\r\n")]
	[InlineData("Timezone DB Version: 1.003\r\n")]
	[InlineData("")]
	public async Task Open_OfAReleaseThatIsNotSupported_FailsBeforeTheConsoleIsRead(string rows)
	{
		FortinetSpecScript device = new(_time) { ReleaseRows = rows };

		_ = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => device.OpenAsync());

		Assert.Equal(["get system status | grep Virtual", "get system status | grep Version"], device.Lines.Where(static line => line != "exit"));
	}

	[Theory]
	[InlineData("Virtual domain configuration: disable\r\n", false)]
	[InlineData("  Virtual domain configuration: disable   \r\n", false)]
	[InlineData("", false)]
	[InlineData("Virtual domains status: 1 in NAT mode, 0 in TP mode\r\n", false)]
	[InlineData("Virtual domain configuration: multiple\r\n", true)]
	[InlineData("  Virtual domain configuration: split-task  \r\n", true)]
	[InlineData("Virtual domains status: 2\r\nVirtual domain configuration: enable\r\n", true)]
	public async Task Open_UsesTheGlobalScopeOnlyWithVirtualDomains(string rows, bool virtualDomains)
	{
		FortinetSpecScript device = new(_time) { VirtualDomainRows = rows };

		await using (DeviceSession session = await device.OpenAsync())
		{
		}

		string[] expected = virtualDomains
			? ["config global", FortinetSpecScript.SHOW_CONSOLE, "end", "config global", .. _switchToStandard, "end", "config global", "config system console", "set output more", "end", "end", "exit"]
			: [FortinetSpecScript.SHOW_CONSOLE, .. _switchToStandard, .. _restore];
		Assert.Equal(expected, device.Lines.Skip(2));
		Assert.Equal("more", device.OutputMode);
	}

	[Fact]
	public async Task Open_ReadsAPaddedRow_WhenLineEndsAreNotNormalized()
	{
		FortinetSpecScript device = new(_time) { ConsoleReply = "config system console\r\n\t set output \t standard \t\r\nend\r\n" };

		await using DeviceSession session = await device.OpenAsync(normalizeLineEndings: false);

		Assert.Equal(3, device.Lines.Count);
	}

	[Fact]
	public async Task Open_DoesNotTakeAStatementWithoutIndentationForTheSetting()
	{
		FortinetSpecScript device = new(_time)
		{
			ReleaseRows = "Version: FortiGate-60F v6.4.9,build1\r\n",
			ConsoleReply = "config system console\r\nset output more\r\nend\r\n",
		};

		_ = await Assert.ThrowsAsync<DeviceModeException>(() => device.OpenAsync());

		Assert.DoesNotContain("config system console", device.Lines);
	}

	[Theory]
	[InlineData(true, false)]
	[InlineData(false, false)]
	[InlineData(true, true)]
	public async Task Open_WithoutEchoVerification_WaitsForTheConsoleSettingsBehindALatePrompt(bool late, bool virtualDomains)
	{
		FortinetSpecScript device = new(_time)
		{
			VirtualDomainRows = virtualDomains ? "Virtual domain configuration: multiple\r\n" : string.Empty,
			LatePromptBefore = late ? FortinetSpecScript.SHOW_CONSOLE : null,
		};

		await using DeviceSession session = await device.OpenAsync(verifyEcho: false);

		Assert.Equal("standard", device.OutputMode);
		_ = Assert.Single(device.Lines, static line => line == FortinetSpecScript.SHOW_CONSOLE);
	}

	[Theory]
	[InlineData("config system console\r\n    set output paged\r\nend\r\n")]
	[InlineData("config system console\r\n    set login enable\r\nend\r\n")]
	public async Task Open_WithAModeItCannotRecognise_FailsAndChangesNothing(string reply)
	{
		FortinetSpecScript device = new(_time) { ConsoleReply = reply };

		_ = await Assert.ThrowsAsync<DeviceModeException>(() => device.OpenAsync());

		Assert.DoesNotContain("config system console", device.Lines);
	}

	[Theory]
	[InlineData("config system console")]
	[InlineData("set output standard")]
	[InlineData("end")]
	public async Task Open_WhenALineOfTheChangeIsRejected_NamesItAndOwesNoRestore(string line)
	{
		FortinetSpecScript device = new(_time);
		device.Replies.Add(line, "command parse error before 'x'");

		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => device.OpenAsync());

		Assert.Contains($"'{line}'", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("set output more", device.Lines);
	}

	[Fact]
	public async Task Open_WhenTheEndOfTheBlockIsNotAnswered_TimesOutAndWritesNothingMore()
	{
		FortinetSpecScript device = new(_time);
		device.Silent.Add("end");

		_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => device.OpenAsync());

		Assert.Equal("end", device.Lines[^1]);
	}

	[Theory]
	[InlineData(true)]
	[InlineData(false)]
	public async Task Open_WhenTheScopeIsNotConfirmed_FailsAsAModeThatNamesGlobalAccess(bool rejected)
	{
		FortinetSpecScript device = new(_time) { VirtualDomainRows = "Virtual domain configuration: multiple\r\n" };
		if (rejected)
		{
			device.Replies.Add("config global", "Unknown action 0");
		}
		else
		{
			device.Silent.Add("config global");
		}

		DeviceModeException failure = await Assert.ThrowsAsync<DeviceModeException>(() => device.OpenAsync());

		Assert.Contains("global", failure.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("config system console", device.Lines);
	}

	[Fact]
	public async Task Close_WhenARestoreStepIsNotAnswered_WritesOnlyTheLogoutAfterIt()
	{
		FortinetSpecScript device = new(_time);
		RecordingLogger logger = new();
		DeviceSession session = await device.OpenAsync(sessionCloseTimeout: TimeSpan.FromMinutes(1), logger: logger);
		device.Silent.Add("set output more");

		await session.DisposeAsync();

		Assert.Equal(["set output more", "exit"], device.Lines.TakeLast(2));
		_ = Assert.Single(logger.Events, static entry => entry.EventId == FortinetLogBlock.IGNORED_FAILURE);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task Close_ThatIsCutOff_LogsOutOnlyWhenTheShellStateIsKnown(bool unknown)
	{
		// The close has less time than a read, so the unanswered restore step is cut off and not timed out.
		FortinetSpecScript device = new(_time);
		RecordingLogger logger = new();
		DeviceSession session = await device.OpenAsync(sessionCloseTimeout: TimeSpan.FromSeconds(5), logger: logger);
		if (unknown)
		{
			device.Silent.Add("show slow");
			_ = await Assert.ThrowsAsync<DeviceReadTimeoutException>(() => session.SendCommandAsync("show slow", cancellationToken: TestSessions.Token));
		}

		device.Silent.Add("set output more");
		await session.DisposeAsync();

		Assert.Equal(unknown ? "set output more" : "exit", device.Lines[^1]);
		Assert.True(device.Transport.Disposed);
		Assert.DoesNotContain(logger.Events, static entry => entry.EventId == FortinetLogBlock.IGNORED_FAILURE);
	}

	[Fact]
	public async Task Close_AfterASendThatLeftABlockOpen_AbortsItBeforeTheRestore()
	{
		FortinetSpecScript device = new(_time);
		DeviceSession session = await device.OpenAsync();
		_ = await session.SendConfigAsync(["config system admin"], cancellationToken: TestSessions.Token);

		await session.DisposeAsync();

		Assert.Equal(["config system admin", "abort", .. _restore], device.Lines.TakeLast(6));
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("  ")]
	public async Task Open_AnswersTheBannerOnce(string trailing)
	{
		FortinetSpecScript device = new(_time);
		device.ShowBanner("#### Authorized use only ####\r\n(Press 'a' to accept):", trailing);

		await using DeviceSession session = await device.OpenAsync();

		_ = Assert.Single(device.Transport.Writes, static write => write == "a\r");
	}

	[Theory]
	[InlineData("Press 'a' to accept:")]
	[InlineData("Type (Press 'a' to accept):")]
	[InlineData("(Press 'A' to accept):")]
	[InlineData("(Press 'a' to accept): later")]
	[InlineData("You have to accept the terms of use.")]
	public async Task Open_WhenTheTextDoesNotEndWithTheWholeBannerLine_WritesNoAnswer(string banner)
	{
		FortinetSpecScript device = new(_time);
		device.ShowBanner("#### Authorized use only ####\r\n" + banner);

		Task<DeviceSession> open = device.OpenAsync();
		Exception? failure = await Record.ExceptionAsync(() => open);

		Assert.True(failure is null or DeviceReadTimeoutException, failure?.ToString());
		Assert.DoesNotContain("a\r", device.Transport.Writes);
		if (failure is null)
		{
			await (await open).DisposeAsync();
		}
	}

	[Fact]
	public async Task Open_WithoutABanner_WritesNoAnswer()
	{
		FortinetSpecScript device = new(_time);

		await using DeviceSession session = await device.OpenAsync();

		Assert.DoesNotContain("a\r", device.Transport.Writes);
	}

	[Theory]
	[InlineData("Version: Fortigate-VM64 v6.0.0")]
	[InlineData("Version: FortiGate-VM64-HV v8.0.3")]
	[InlineData("fortios")]
	public void Detection_HasOneSpecificSignatureOnTheStatusReply(string reply)
	{
		DetectionSignature signature = Assert.Single(FortinetPlatform.Fingerprints);

		Assert.Equal("get system status", signature.Command);
		Assert.Equal(DetectionSignature.SPECIFIC_PRIORITY, signature.Priority);
		Assert.Matches(new Regex(signature.Pattern, signature.Options), reply);
	}
}
