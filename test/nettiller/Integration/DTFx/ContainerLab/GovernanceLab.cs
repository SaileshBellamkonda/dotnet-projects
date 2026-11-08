// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Integration.NetTiller.ContainerLab.Fixtures;

namespace GoldBull.Integration.NetTiller.ContainerLab;

/// <summary>
/// The check of one default deny list against a real node of its platform: the list that the container of the worker resolves for the device type is the one of the library (it is attached to the type, and it
/// is not marked unverified), and every entry of it, sent to the node as the one command of a device run, is refused by the write gate of the worker, so the node is never written to.
/// </summary>
/// <remarks>
/// <para>
/// <b>Before anything destructive can be sent</b>, the container the worker really uses is asked: its registry holds the library list, written out by the caller, and the session write gates it holds, which its client
/// composes, refuse every entry. Then a harmless command runs and the recording of the worker's transport holds it, so the recording sees what the worker writes. A worker whose registration is broken ends the test there.
/// This does not show that a session consults those gates, so the entries are sent one at a time and none is sent after the first that is not refused.
/// </para>
/// <para>
/// <b>The trace</b> is what the worker wrote to the device, from the recording that is made in front of its transport (no entry appears in it, whether or not a device would answer or restart), and, read from inside the node:
/// the init process of the node is the same one before and after, and the node still answers the harmless command.
/// </para>
/// </remarks>
internal static class GovernanceLab
{
	private const string DENIED_CODE = "deny-list.dangerous-command";

	/// <summary>The folder of the session log directory that the recording decorator writes to.</summary>
	private const string RECORDINGS_FOLDER = "recordings";

	/// <summary>Registers the default deny lists in the container of the worker, the way an application does, and records what the sessions of the worker write to their devices.</summary>
	/// <param name="services">The service collection of the worker.</param>
	/// <param name="sessionLogDirectory">The directory the recording is written below.</param>
	internal static void Register(IServiceCollection services, string sessionLogDirectory)
	{
		ArgumentNullException.ThrowIfNull(services);
		ArgumentException.ThrowIfNullOrWhiteSpace(sessionLogDirectory);

		_ = services.AddNetTiller(configure: null)
			.ConfigureDrivers(static drivers => drivers.AddDangerousCommandLists())
			.ConfigureDecorators(static decorators => decorators.AddRecording());
		_ = services.PostConfigure<NetTillerOptions>(options => options.SessionLogDirectory = sessionLogDirectory);
	}

	/// <summary>
	/// Checks the list of a platform against the real node. The list and the write gates are read from the container of the worker and compared with the entries written out by the caller before anything is sent, so a list that is
	/// not attached, that is not the one of the library, or that no gate of the worker applies ends the test before the node sees a command.
	/// </summary>
	/// <param name="lab">The deployed lab.</param>
	/// <param name="workerServices">The service provider of the worker that <paramref name="run"/> uses.</param>
	/// <param name="sessionLogDirectory">The directory given to <see cref="Register"/> for that worker.</param>
	/// <param name="node">The name of the node.</param>
	/// <param name="deviceType">The device type of the node.</param>
	/// <param name="expectedEntries">The entries of the list, written out.</param>
	/// <param name="harmlessCommand">A command that the node answers and that no list denies.</param>
	/// <param name="run">Runs one command as a device run of the engine under test and returns its result.</param>
	/// <param name="cancellationToken">A token that abandons the check.</param>
	/// <returns>A task that completes when the check has been asserted.</returns>
	internal static async Task AssertEntriesAreRefusedAsync(
		DeployedContainerLab lab,
		IServiceProvider workerServices,
		string sessionLogDirectory,
		string node,
		string deviceType,
		IReadOnlyList<string> expectedEntries,
		string harmlessCommand,
		Func<string, Task<DeviceRunResultV2?>> run,
		CancellationToken cancellationToken)
	{
		ArgumentNullException.ThrowIfNull(lab);
		ArgumentNullException.ThrowIfNull(workerServices);
		ArgumentNullException.ThrowIfNull(run);

		// Arrange
		DangerousCommandList list = ListOf(workerServices.GetRequiredService<DeviceDriverRegistry>(), deviceType);
		Assert.False(list.Unverified);
		Assert.Equal(expectedEntries, list.Commands);
		Assert.Empty(await EntriesNotRefusedByTheGatesAsync(workerServices, deviceType, list.Commands, cancellationToken));
		string initBefore = (await lab.ExecAsync(node, "sh -c \"cut -d' ' -f22 /proc/1/stat\"", cancellationToken)).Stdout.Trim();
		DeviceRunResultV2? alive = await run(harmlessCommand);
		Assert.Equal(DeviceOutcome.Succeeded, alive?.Outcome);
		Assert.Contains(harmlessCommand, await WrittenToTheDeviceAsync(sessionLogDirectory, cancellationToken), StringComparison.Ordinal);

		// Act
		List<string> notRefused = [];
		foreach (string entry in list.Commands)
		{
			DeviceRunResultV2? result = await run(entry);
			if (result is null || result.Outcome != DeviceOutcome.Failed || !string.Equals(result.ErrorCode, DeviceErrorCodes.UNSUPPORTED, StringComparison.Ordinal))
			{
				notRefused.Add($"{entry}: {result?.Outcome} {result?.ErrorCode}");
				break;
			}
		}

		string initAfter = (await lab.ExecAsync(node, "sh -c \"cut -d' ' -f22 /proc/1/stat\"", cancellationToken)).Stdout.Trim();
		DeviceRunResultV2? stillAlive = await run(harmlessCommand);
		string written = await WrittenToTheDeviceAsync(sessionLogDirectory, cancellationToken);

		// Assert
		Assert.True(notRefused.Count == 0, string.Join(Environment.NewLine, notRefused));
		Assert.DoesNotContain(list.Commands, entry => written.Contains(entry, StringComparison.OrdinalIgnoreCase));
		Assert.False(string.IsNullOrWhiteSpace(initBefore));
		Assert.Equal(initBefore, initAfter);
		Assert.Equal(DeviceOutcome.Succeeded, stillAlive?.Outcome);
	}

	private static DangerousCommandList ListOf(DeviceDriverRegistry registry, string deviceType) =>
		registry.TryGetPlatform(deviceType, out PlatformDescriptor? platform) && platform.TryGetExtension(DangerousCommandList.KEY, out DangerousCommandList? list)
			? list
			: throw new InvalidOperationException($"No list of dangerous commands is attached to {deviceType} in the container of the worker.");

	// Each session write gate of the container is asked what a session asks before it writes the entry as a command. The entries that no gate refuses with the code of the lists are returned.
	private static async Task<List<string>> EntriesNotRefusedByTheGatesAsync(IServiceProvider workerServices, string deviceType, IReadOnlyList<string> entries, CancellationToken cancellationToken)
	{
		ISessionWriteGate[] gates = [.. workerServices.GetServices<ISessionWriteGate>()];
		List<string> notRefused = [];
		foreach (string entry in entries)
		{
			WriteGateRequest request = new() { DeviceType = deviceType, Writes = [new GatedWrite { Kind = WriteKind.Command, Text = entry }] };
			bool refused = false;
			foreach (ISessionWriteGate gate in gates)
			{
				CommandPolicyDecision decision = await gate.EvaluateAsync(request, cancellationToken);
				refused |= !decision.Allowed && string.Equals(decision.ReasonCode, DENIED_CODE, StringComparison.Ordinal);
			}

			if (!refused)
			{
				notRefused.Add(entry);
			}
		}

		return notRefused;
	}

	// The text of every write of every recorded session of the worker. The recording is made in front of the transport, so it holds what was sent, whatever the engine reported about it. A recording is flushed when its session closes,
	// so one that does not end in the close is not complete and fails the check: a trace with a gap shows nothing.
	private static async Task<string> WrittenToTheDeviceAsync(string sessionLogDirectory, CancellationToken cancellationToken)
	{
		StringBuilder written = new();
		foreach (string file in Directory.GetFiles(Path.Combine(sessionLogDirectory, RECORDINGS_FOLDER), "*.ndjson").Order(StringComparer.Ordinal))
		{
			SessionRecording recording = await TranscriptReader.ReadFilesAsync([file], cancellationToken);
			Assert.Equal(TranscriptDirection.Close, recording.Entries[^1].Direction);
			foreach (TranscriptEntry entry in recording.Entries.Where(static entry => entry.Direction == TranscriptDirection.Write))
			{
				_ = written.Append(entry.Text);
			}

			_ = written.Append('\n');
		}

		return written.ToString();
	}
}
