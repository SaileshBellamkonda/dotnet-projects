// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>Tests of the operation spec and intents of each write, which policy and the write gate judge up front.</summary>
public sealed class NetConfWriteSpecTests
{
	private static NetConfEdit Edit(NetConfEditRequest request) => NetConfEditBuilder.Prepare(request, 1 << 20);

	private static NetConfEditRequest Request => new() { ConfigXml = "<system xmlns=\"urn:secret\"><password>secret</password></system>", SaveToStartup = true };

	private static string Intents(DeviceOperationSpec spec) => string.Join("; ", spec.Writes.Select(static write => $"{write.Kind}: {write.Text}"));

	/// <summary>A transaction is one write with an intent for each step that writes.</summary>
	[Fact]
	public void ApplyChange_StatesEachStep()
	{
		DeviceOperationSpec spec = NetConfOperations.ApplyChange(Request, Edit(Request), confirmTimeout: null, plan: null);
		DeviceOperationSpec running = NetConfOperations.ApplyChange(Request with { Target = NetConfDatastore.Running, SaveToStartup = false }, Edit(Request), confirmTimeout: null, plan: null);

		Assert.Equal(("netconf.apply-change", DeviceOperationAccess.Write, 1), (spec.Name, spec.Access, spec.ItemCount));
		Assert.Equal("Operation: netconf edit-config candidate system; Commit: netconf commit; Save: netconf copy-config running startup", Intents(spec));
		Assert.Equal("Operation: netconf edit-config running system", Intents(running));
		Assert.False(spec.Writes[1].Commit!.Confirmed);
		Assert.False(spec.DryRun);
	}

	/// <summary>A confirmed commit states its timeout and no token.</summary>
	[Fact]
	public void ApplyConfirmed_StatesTheTimeout()
	{
		NetConfEditRequest request = Request with { SaveToStartup = false, PersistToken = "canary-token-0123456789" };

		DeviceOperationSpec spec = NetConfOperations.ApplyChange(request, Edit(request), TimeSpan.FromSeconds(90), plan: "lock candidate");

		Assert.Equal("netconf.apply-confirmed", spec.Name);
		Assert.Equal("Operation: netconf edit-config candidate system; Commit: netconf commit confirmed timeout=90", Intents(spec));
		Assert.Equal((true, TimeSpan.FromSeconds(90)), (spec.Writes[1].Commit!.Confirmed, spec.Writes[1].Commit!.ConfirmDelay!.Value));
		Assert.Equal((true, "lock candidate"), (spec.DryRun, spec.PlannedText));
	}

	/// <summary>Each other write: its name, access, intent and kind.</summary>
	[Fact]
	public void TheOtherWrites()
	{
		DeviceOperationSpec[] specs =
		[
			NetConfOperations.ConfirmCommit(plan: null),
			NetConfOperations.CancelCommit(plan: null),
			NetConfOperations.DiscardChanges(plan: null),
			NetConfOperations.CopyConfig(NetConfDatastore.Running, NetConfDatastore.Startup, plan: null),
			NetConfOperations.DeleteConfig(plan: null),
			NetConfOperations.Validate(NetConfDatastore.Candidate, plan: null),
			NetConfOperations.Lock(NetConfDatastore.Candidate),
			NetConfOperations.Unlock(NetConfDatastore.Candidate),
			NetConfOperations.EditConfig(Request, Edit(Request), plan: null),
			NetConfOperations.Commit(TimeSpan.FromSeconds(60)),
			NetConfOperations.KillSession(),
		];

		Assert.Equal(
			[
				"netconf.confirm-commit Write Commit: netconf confirm-commit",
				"netconf.cancel-commit Write Operation: netconf cancel-commit",
				"netconf.discard-changes Write Operation: netconf discard-changes candidate",
				"netconf.copy-config Write Save: netconf copy-config running startup",
				"netconf.delete-config Write Operation: netconf delete-config startup",
				"netconf.validate Write Operation: netconf validate candidate",
				"netconf.lock Write Operation: netconf lock candidate",
				"netconf.unlock Write Operation: netconf unlock candidate",
				"netconf.edit-config Write Operation: netconf edit-config candidate system",
				"netconf.commit Write Commit: netconf commit confirmed timeout=60",
				"netconf.kill-session Control Operation: netconf kill-session",
			],
			specs.Select(static spec => $"{spec.Name} {spec.Access} {Intents(spec)}"));
		Assert.Equal("netconf copy-config candidate running", Assert.Single(NetConfOperations.CopyConfig(NetConfDatastore.Candidate, NetConfDatastore.Running, plan: null).Writes).Text);
	}

	/// <summary>The operations that the deny lists refuse.</summary>
	[Fact]
	public void TheDescriptor_ListsTheDangerousOperations() =>
		Assert.Equal(["netconf.kill-session", "netconf.delete-config", "netconf.discard-changes", "netconf.copy-config"], NetConfDescriptor.Instance.DangerousOperations);
}
