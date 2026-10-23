// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Governance;

/// <summary>
/// Tests of the list of commands or lines that a caller hands to the client: the policies judge a copy that the client takes at the start of the call, and the call runs exactly that copy, so a hook that holds an approval while the caller
/// changes the list (add, replace, remove, clear), or swaps in a command that the policy would refuse, changes nothing that reaches the device.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CallerListSnapshotTests
{
	private const string WINDOW = "policy.change-window";

	private const string REFUSED = "policy.reload-refused";

	private readonly ManualTimeProvider _time = new();

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static DeviceTarget LinuxTarget => ClientRig.Target;

	private static DeviceTarget CiscoTarget => new(ClientRig.HOST, DeviceType: "cisco_ios");

	/// <summary>Gets the ways in which a hook changes the list of the caller while it holds the approval.</summary>
	/// <value>The name of the change.</value>
	public static TheoryData<string> Changes => ["add", "replace", "remove", "clear"];

	private ApprovalOperationFilter Filter(params IReadOnlyList<IApprovalHook> hooks) => new(hooks, _time, TimeSpan.FromSeconds(30));

	private static RecordingCommandPolicy Asking() => new() { Decision = CommandPolicyDecision.RequireApproval(WINDOW) };

	// A hook that approves what was asked after it has changed the list that the caller handed over, the way a caller on another thread can while the hook waits.
	private static RecordingApprovalHook ChangingThenApproving(List<string> list, Action<List<string>> change) =>
		new()
		{
			Handler = (context, _) =>
			{
				change(list);
				return ValueTask.FromResult(ApprovalDecision.Approve(context.ApprovalReasonCodes));
			},
		};

	private static Action<List<string>> Change(string how, string other) =>
		how switch
		{
			"add" => list => list.Add(other),
			"replace" => list => list[0] = other,
			"remove" => static list => list.RemoveAt(list.Count - 1),
			_ => static list => list.Clear(),
		};

	private static void AssertWritesInOrder(IEnumerable<string> writes, params IReadOnlyList<string> expected)
	{
		string[] seen = [.. writes];
		int position = -1;
		foreach (string command in expected)
		{
			int index = Array.FindIndex(seen, write => write.Contains(command, StringComparison.Ordinal));
			Assert.True(index > position, $"'{command}' was not written after the one before it.");
			Assert.Single(seen, write => write.Contains(command, StringComparison.Ordinal));
			position = index;
		}
	}

	/// <summary>
	/// Verifies that a batch runs exactly the commands that the policies judged, whatever the hook does to the list of the caller while it holds the approval: the commands the caller added are not written, the one it replaced and the one it removed
	/// are still written, and a list that it emptied still runs.
	/// </summary>
	/// <param name="how">The change that the hook makes.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Changes))]
	public async Task SendCommandsAsync_WhenTheHookChangesTheCallersList_RunsExactlyTheJudgedCommands(string how)
	{
		// Arrange
		List<string> commands = ["uname -r", "uname -a"];
		using ClientRig rig = new(filters: [Filter(ChangingThenApproving(commands, Change(how, "uname -m")))], time: _time, policies: [Asking()]);

		// Act
		IReadOnlyList<CommandResult> results = await rig.Client.SendCommandsAsync(LinuxTarget, commands, cancellationToken: Ct);

		// Assert
		string[] writes = [.. Assert.Single(rig.Transports.Transports).Writes];
		Assert.Equal(2, results.Count);
		AssertWritesInOrder(writes, "uname -r", "uname -a");
		Assert.DoesNotContain(writes, static write => write.Contains("uname -m", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a command that the policy would refuse is never written when the hook swaps it into the list after the approval: the policy judged the list as it was, and the batch runs that list.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendCommandsAsync_WhenTheHookSwapsInACommandThePolicyRefuses_NeverWritesIt()
	{
		// Arrange
		List<string> commands = ["uname -r", "uname -a"];
		using ClientRig rig = new(filters: [Filter(ChangingThenApproving(commands, static list => list[0] = "reload now"))], time: _time, policies: [new ReloadRefusingPolicy()]);

		// Act
		_ = await rig.Client.SendCommandsAsync(LinuxTarget, commands, cancellationToken: Ct);

		// Assert
		string[] writes = [.. Assert.Single(rig.Transports.Transports).Writes];
		AssertWritesInOrder(writes, "uname -r", "uname -a");
		Assert.DoesNotContain(writes, static write => write.Contains("reload", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that a configuration send applies exactly the lines that the policies judged, whatever the hook does to the list of the caller while it holds the approval.
	/// </summary>
	/// <param name="how">The change that the hook makes.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[MemberData(nameof(Changes))]
	public async Task SendConfigAsync_WhenTheHookChangesTheCallersList_AppliesExactlyTheJudgedLines(string how)
	{
		// Arrange
		ScriptedDeviceFarm farm = new(_time) { CiscoStartsPrivileged = true };
		List<string> lines = ["interface Loopback1", "description judged"];
		using ClientRig rig = new(filters: [Filter(ChangingThenApproving(lines, Change(how, "description swapped")))], time: _time, policies: [Asking()], sessions: farm.Factory);

		// Act
		_ = await rig.Client.SendConfigAsync(CiscoTarget, lines, cancellationToken: Ct);

		// Assert
		Assert.Equal(["interface Loopback1", "description judged"], Assert.Single(farm.CiscoDevices).AppliedConfig);
	}

	/// <summary>
	/// Verifies that a configuration line that the policy would refuse is never applied when the hook swaps it into the list after the approval.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task SendConfigAsync_WhenTheHookSwapsInALineThePolicyRefuses_NeverAppliesIt()
	{
		// Arrange
		ScriptedDeviceFarm farm = new(_time) { CiscoStartsPrivileged = true };
		List<string> lines = ["interface Loopback1", "description judged"];
		using ClientRig rig = new(filters: [Filter(ChangingThenApproving(lines, static list => list[1] = "reload now"))], time: _time, policies: [new ReloadRefusingPolicy()], sessions: farm.Factory);

		// Act
		_ = await rig.Client.SendConfigAsync(CiscoTarget, lines, cancellationToken: Ct);

		// Assert
		Assert.Equal(["interface Loopback1", "description judged"], Assert.Single(farm.CiscoDevices).AppliedConfig);
	}

	// Asks for approval for a request, and refuses a request with a command that says reload.
	private sealed class ReloadRefusingPolicy : ICommandPolicy
	{
		public CommandPolicyDecision Evaluate(PolicyContext context, IReadOnlyList<string> commands) =>
			commands.Any(static command => command.Contains("reload", StringComparison.Ordinal)) ? CommandPolicyDecision.Deny(REFUSED) : CommandPolicyDecision.RequireApproval(WINDOW);
	}
}
