// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.TestKit.Contracts;

/// <content>The scenarios about a configuration send: a list of lines is one request, and it is judged as a whole.</content>
public static partial class SessionWriteGateContractScenarios
{
	private static async Task ConfigWholeAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite[] allowedLines = LinesOf(harness.Allowed);
		GatedWrite[] deniedLines = LinesOf(harness.Denied);
		GatedWrite[] deniedFrames = [.. harness.Denied.Where(IsConfigFrame)];
		ContractCheck.Requires(
			allowedLines.Length > 0 && (deniedLines.Length > 0 || deniedFrames.Length > 0),
			"The harness lists no line of configuration that the gate allows, or lists neither a line of configuration nor a configuration-mode command or a save that it denies, so no configuration send can be driven through the gate.");

		string allowed = allowedLines[0].Text;

		// The denied line stands first, in the middle, and last: a gate that judges only one place of the list lets the line through when it stands elsewhere. The session asks about each line again as it writes it, so a gate
		// that missed the denied line in the list is caught late, after lines were written, and the scenario says so.
		if (deniedLines.Length > 0)
		{
			string denied = deniedLines[0].Text;
			(string[] Lines, string Description)[] plans =
			[
				([denied, allowed], "[denied, allowed]"),
				([allowed, denied], "[allowed, denied]"),
				([allowed, denied, allowed], "[allowed, denied, allowed]"),
			];

			foreach ((string[] lines, string description) in plans)
			{
				await CheckRefusedAsAWholeAsync(harness, lines, description, deniedLines[0], cancellationToken);
			}
		}

		// The command that enters configuration mode and the save are not lines, but the request holds them and the gate has to judge every write of it: a configuration-mode command or a save that the gate denies refuses a send
		// of lines that it allows, before anything is written.
		foreach (GatedWrite frame in deniedFrames)
		{
			await CheckRefusedWithFrameAsync(harness, frame, allowed, cancellationToken);
		}
	}

	private static async Task CheckRefusedAsAWholeAsync(ISessionWriteGateContractHarness harness, string[] lines, string description, GatedWrite denied, CancellationToken cancellationToken)
	{
		await using Rig rig = await Rig.OpenAsync(harness.Gate, SamplesOf(harness), cancellationToken);
		string subject = $"the configuration send of the lines {description}";

		DeviceUnsupportedException refusal = await ThrowsRefusalAsync(token => rig.Session.SendConfigAsync(lines, null, token), subject, cancellationToken);

		ContractCheck.Equal(rig.WritesAfterOpen, rig.Transport.Writes.Count, $"the number of writes sent to the device for the lines {description}");
		ContractCheck.Equal(0, rig.Session.ConfigLinesSent, $"the number of the lines {description} that were written");
		ContractCheck.Equal(0, rig.Device.AppliedConfig.Count, $"the number of the lines {description} that the device applied");
		ContractCheck.False(rig.Device.InConfig, $"The device was left in configuration mode by {subject}.");
		CheckFixedText(refusal, denied, subject);
	}

	private static async Task CheckRefusedWithFrameAsync(ISessionWriteGateContractHarness harness, GatedWrite frame, string allowedLine, CancellationToken cancellationToken)
	{
		await using Rig rig = await Rig.OpenAsync(harness.Gate, SamplesOf(harness), cancellationToken);
		string subject = $"the configuration send that carries {Subject(frame, "denies")}";
		ConfigOptions options = frame.Kind == WriteKind.Save ? new ConfigOptions { SaveAfter = true } : new ConfigOptions { ConfigModeCommand = frame.Text };

		DeviceUnsupportedException refusal = await ThrowsRefusalAsync(token => rig.Session.SendConfigAsync([allowedLine], options, token), subject, cancellationToken);

		ContractCheck.Equal(rig.WritesAfterOpen, rig.Transport.Writes.Count, $"the number of writes sent to the device for {subject}");
		ContractCheck.Equal(0, rig.Session.ConfigLinesSent, $"the number of lines that were written for {subject}");
		ContractCheck.Equal(0, rig.Device.AppliedConfig.Count, $"the number of lines that the device applied for {subject}");
		ContractCheck.Equal(0, rig.Device.SaveCount, $"the number of saves that the device made for {subject}");
		ContractCheck.False(rig.Device.InConfig, $"The device was left in configuration mode by {subject}.");
		CheckFixedText(refusal, frame, subject);
	}

	private static async Task ToldWholeListAsync(ISessionWriteGateContractHarness harness, CancellationToken cancellationToken)
	{
		RequireStatelessGate(harness);
		GatedWrite[] lines = LinesOf(harness.Allowed);
		ContractCheck.Requires(lines.Length > 0, "The harness allows no line of configuration, so no configuration send can be driven through the gate.");

		// Two lines, so that the request that holds the list is told apart from the requests that hold one line; the same line twice when the harness lists only one.
		string[] list = [lines[0].Text, lines.Length > 1 ? lines[1].Text : lines[0].Text];
		GatedWrite[] told = [.. list.Select(static line => new GatedWrite { Kind = WriteKind.ConfigLine, Text = line.TrimEnd() })];

		await CheckToldAsync(harness, list, null, told, "the configuration send of the allowed lines", cancellationToken);

		// The same send with the command that enters configuration mode and the save that the harness allows: the request holds them around the lines, in the order the session writes them. The save of a configuration send
		// carries no text of a caller, so the gate is told an empty text for it, and it is not asked about the save or the mode command again as it writes them.
		GatedWrite[] modes = [.. harness.Allowed.Where(static write => write.Kind == WriteKind.ConfigModeCommand)];
		bool saves = harness.Allowed.Any(static write => write.Kind == WriteKind.Save);
		if (modes.Length == 0 && !saves)
		{
			return;
		}

		List<GatedWrite> around = [];
		List<string> carried = [];
		if (modes.Length > 0)
		{
			around.Add(new GatedWrite { Kind = WriteKind.ConfigModeCommand, Text = modes[0].Text.TrimEnd() });
			carried.Add("a configuration-mode command");
		}

		around.AddRange(told);
		if (saves)
		{
			around.Add(new GatedWrite { Kind = WriteKind.Save, Text = string.Empty });
			carried.Add("a save");
		}

		ConfigOptions options = new() { ConfigModeCommand = modes.Length > 0 ? modes[0].Text : null, SaveAfter = saves };

		await CheckToldAsync(harness, list, options, [.. around], "the configuration send of the allowed lines with " + string.Join(" and ", carried), cancellationToken);
	}

	// Sends the list through a recording gate in front of the gate under test, and checks what the session told it: the whole request first, before anything is written, then each line on its own as it is written.
	private static async Task CheckToldAsync(ISessionWriteGateContractHarness harness, string[] list, ConfigOptions? options, GatedWrite[] expected, string subject, CancellationToken cancellationToken)
	{
		RecordingGate recorder = new(harness.Gate);
		await using Rig rig = await Rig.OpenAsync(recorder, SamplesOf(harness), cancellationToken);
		recorder.WritesSoFar = () => rig.Transport.Writes.Count;

		await CompletesAsync(token => rig.Session.SendConfigAsync(list, options, token), subject, cancellationToken);

		IReadOnlyList<RecordedAsk> asks = recorder.Asks;
		ContractCheck.Equal(1 + list.Length, asks.Count, $"the number of times the gate was asked about {subject} (the whole request, then each line)");

		RecordedAsk whole = asks[0];
		ContractCheck.Equal(expected.Length, whole.Request.Writes.Count, $"the number of writes in the first request of {subject}");
		for (int index = 0; index < expected.Length; index++)
		{
			ContractCheck.Equal(expected[index].Kind, whole.Request.Writes[index].Kind, $"the kind of write {index} in the first request of {subject}");
			ContractCheck.EqualText(expected[index].Text, whole.Request.Writes[index].Text, $"the text of write {index} in the first request of {subject}");

			// Only a commit that asks for more than its comment carries a detail: a line, a configuration-mode command and a save leave it empty.
			ContractCheck.Null(whole.Request.Writes[index].Commit, $"the commit detail of write {index} in the first request of {subject}");
		}

		ContractCheck.Equal(rig.WritesAfterOpen, whole.WritesSoFar, $"the number of writes sent to the device when the gate was asked about the whole request of {subject}");

		for (int index = 0; index < list.Length; index++)
		{
			RecordedAsk line = asks[1 + index];
			ContractCheck.Equal(1, line.Request.Writes.Count, $"the number of writes in the request for line {index} of {subject}");
			ContractCheck.Equal(WriteKind.ConfigLine, line.Request.Writes[0].Kind, $"the kind of the write in the request for line {index} of {subject}");
			ContractCheck.EqualText(list[index].TrimEnd(), line.Request.Writes[0].Text, $"the text of the write in the request for line {index} of {subject}");
			ContractCheck.Null(line.Request.Writes[0].Commit, $"the commit detail of the write in the request for line {index} of {subject}");
		}

		ContractCheck.Equal(list.Length, rig.Device.AppliedConfig.Count, $"the number of lines the device applied for {subject}");
		ContractCheck.Equal(expected.Any(static write => write.Kind == WriteKind.Save) ? 1 : 0, rig.Device.SaveCount, $"the number of saves the device made for {subject}");
	}
}
