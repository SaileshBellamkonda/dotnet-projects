// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Text.RegularExpressions;

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Pins what a committing send writes on the platform families that have no shared candidate configuration, so that the automatic rollback of Junos and PAN-OS changes nothing for them.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed partial class UnchangedPlatformWriteTests
{
	private const string FIRST_LINE = "set / system information location first";

	private const string SECOND_LINE = "set / system information contact second";

	private readonly ManualTimeProvider _time = new();

	/// <summary>
	/// Verifies everything a send writes, for a send that succeeds, one with a rejected line, and one with a refused commit.
	/// </summary>
	/// <param name="deviceType">A device type of one platform family.</param>
	/// <param name="scenario">What the device does: <c>ok</c>, <c>rejected</c> (the second line) or <c>refused</c> (the commit).</param>
	/// <param name="expected">The writes of the send, joined; <c>{1}</c> and <c>{2}</c> stand for the two lines.</param>
	/// <returns>A task that completes when the checks are done.</returns>
	[Theory]
	[InlineData("cisco_xr", "ok", "\nconfigure terminal\n\n{1}\n{2}\n\ncommit\n\nend\n\n")]
	[InlineData("cisco_xr", "rejected", "\nconfigure terminal\n\n{1}\n{2}\n\nend\nno\n\n")]
	[InlineData("cisco_xr", "refused", "\nconfigure terminal\n\n{1}\n{2}\n\ncommit\n\nend\nno\n\n")]
	[InlineData("vyos", "ok", "\nconfigure\n\n{1}\n{2}\n\n\ncommit\n\nexit\n\n")]
	[InlineData("vyos", "rejected", "\nconfigure\n\n{1}\n{2}\n\nexit\nexit discard\n\n")]
	[InlineData("vyos", "refused", "\nconfigure\n\n{1}\n{2}\n\n\ncommit\n\nexit\nexit discard\n\n")]
	[InlineData("nokia_srl", "ok", "\nenter candidate private name nettiller-X\n{1}\n{2}\n\ncommit stay\n\nenter running\n")]
	[InlineData("nokia_srl", "rejected", "\nenter candidate private name nettiller-X\n{1}\n{2}\n\ndiscard stay\nenter running\n")]
	[InlineData("nokia_srl", "refused", "\nenter candidate private name nettiller-X\n{1}\n{2}\n\ncommit stay\ndiscard stay\n\nenter running\n")]
	[InlineData("huawei_vrpv8", "ok", "\nsystem-view\n\n{1}\n{2}\n\ncommit\n\nreturn\n\n\n")]
	[InlineData("huawei_vrpv8", "rejected", "\nsystem-view\n\n{1}\n{2}\n\nreturn\nN\n\n")]
	[InlineData("huawei_vrpv8", "refused", "\nsystem-view\n\n{1}\n{2}\n\ncommit\n\nreturn\nN\n\n\n")]
	[InlineData("cisco_ios", "ok", "\nconfigure terminal\n\n{1}\n{2}\n\nend\n\n")]
	[InlineData("cisco_ios", "rejected", "\nconfigure terminal\n\n{1}\n{2}\n\nend\n\n")]
	public async Task SendConfigAsync_OnAPlatformWithoutASharedCandidate_WritesWhatItAlwaysWrote(string deviceType, string scenario, string expected)
	{
		ArgumentNullException.ThrowIfNull(expected);

		// Arrange
		ScriptedDeviceTransport transport = Attach(deviceType, scenario);
		await using DeviceSession session = await TestSessions.OpenAsync(deviceType, transport, _time);
		int before = transport.Writes.Count;
		ConfigOptions options = new() { CommitAfter = deviceType != "cisco_ios" };

		// Act
		_ = await Record.ExceptionAsync(() => session.SendConfigAsync([FIRST_LINE, SECOND_LINE], options, TestSessions.Token));

		// Assert
		string written = CandidateName().Replace(string.Concat(transport.Writes.Skip(before)), "nettiller-X");
		Assert.Equal(expected.Replace("{1}", FIRST_LINE, StringComparison.Ordinal).Replace("{2}", SECOND_LINE, StringComparison.Ordinal), written);
	}

	[GeneratedRegex("nettiller-[0-9a-f]+", RegexOptions.CultureInvariant, 2000)]
	private static partial Regex CandidateName();

	private ScriptedDeviceTransport Attach(string deviceType, string scenario)
	{
		bool refuse = scenario == "refused";
		HashSet<string> rejected;
		Func<ManualTimeProvider, ScriptedDeviceTransport> attach;
		switch (deviceType)
		{
			case "cisco_xr":
				XrScript xr = new("router") { FailCommits = refuse };
				(rejected, attach) = (xr.RejectedConfig, xr.Attach);
				break;
			case "vyos":
				VyosScript vyos = new() { FailCommits = refuse };
				(rejected, attach) = (vyos.RejectedConfig, vyos.Attach);
				break;
			case "nokia_srl":
				NokiaSrlScript srl = new() { FailCommits = refuse };
				(rejected, attach) = (srl.RejectedConfig, srl.Attach);
				break;
			case "huawei_vrpv8":
				HuaweiScript huawei = new(vrpv8: true) { FailCommits = refuse };
				(rejected, attach) = (huawei.RejectedConfig, huawei.Attach);
				break;
			default:
				CiscoIosScript ios = new(startPrivileged: true);
				(rejected, attach) = (ios.RejectedConfig, ios.Attach);
				break;
		}

		if (scenario == "rejected")
		{
			_ = rejected.Add(SECOND_LINE);
		}

		return attach(_time);
	}
}
