// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Governance;
using GoldBull.NetTiller.Core.Operations;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <summary>The operation spec of each operation of the package, which policy judges before the connection is used.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores come from the repository's UPPER_SNAKE_CASE rule for constant fields.")]
internal static class NetConfOperations
{
	internal const string GET = "netconf.get";

	internal const string GET_CONFIG = "netconf.get-config";

	internal const string CAPABILITIES = "netconf.capabilities";

	internal const string DETECT = "netconf.detect";

	/// <summary>The close of a session.</summary>
	internal const string CLOSE_SESSION = "netconf.close-session";

	internal const string KILL_SESSION = "netconf.kill-session";

	internal const string APPLY_CHANGE = "netconf.apply-change";

	internal const string APPLY_CONFIRMED = "netconf.apply-confirmed";

	internal const string CONFIRM_COMMIT = "netconf.confirm-commit";

	internal const string CANCEL_COMMIT = "netconf.cancel-commit";

	internal const string DISCARD_CHANGES = "netconf.discard-changes";

	internal const string COPY_CONFIG = "netconf.copy-config";

	internal const string DELETE_CONFIG = "netconf.delete-config";

	internal const string VALIDATE = "netconf.validate";

	internal const string LOCK = "netconf.lock";

	internal const string UNLOCK = "netconf.unlock";

	internal const string EDIT_CONFIG = "netconf.edit-config";

	internal const string COMMIT = "netconf.commit";

	// get has no datastore of its own; it reads the running configuration and the state.
	internal static DeviceOperationSpec Get(NetConfFilter? filter) => Read(GET, NetConfIntentText.Read("get", NetConfDatastore.Running, filter));

	internal static DeviceOperationSpec GetConfig(NetConfDatastore source, NetConfFilter? filter) => Read(GET_CONFIG, NetConfIntentText.Read("get-config", source, filter));

	internal static DeviceOperationSpec Capabilities() => Read(CAPABILITIES, "netconf capabilities");

	internal static DeviceOperationSpec Detect() => Read(DETECT, "netconf detect the device type");

	internal static DeviceOperationSpec CloseSession() => Read(CLOSE_SESSION, "netconf close-session");

	internal static DeviceOperationSpec KillSession() => new()
	{
		Name = KILL_SESSION,
		Access = DeviceOperationAccess.Control,
		Writes = [new() { Kind = WriteKind.Operation, Text = "netconf kill-session" }],
	};

	/// <summary>A transaction: one write with an intent for each step that writes. A plan makes it a dry run.</summary>
	internal static DeviceOperationSpec ApplyChange(NetConfEditRequest request, NetConfEdit edit, TimeSpan? confirmTimeout, string? plan)
	{
		List<DeviceWriteIntent> writes = [new() { Kind = WriteKind.Operation, Text = NetConfIntentText.Edit(request.Target, edit.Names) }];
		if (request.Target == NetConfDatastore.Candidate)
		{
			writes.Add(CommitIntent(confirmTimeout));
		}

		if (request.SaveToStartup)
		{
			writes.Add(new() { Kind = WriteKind.Save, Text = "netconf copy-config running startup" });
		}

		return new()
		{
			Name = confirmTimeout is null ? APPLY_CHANGE : APPLY_CONFIRMED,
			Access = DeviceOperationAccess.Write,
			Writes = writes,
			ItemCount = edit.Operations,
			DryRun = plan is not null,
			PlannedText = plan,
		};
	}

	internal static DeviceOperationSpec ConfirmCommit(string? plan) => Write(CONFIRM_COMMIT, CommitIntent(confirmTimeout: null) with { Text = "netconf confirm-commit" }, plan);

	internal static DeviceOperationSpec CancelCommit(string? plan) => Write(CANCEL_COMMIT, "netconf cancel-commit", plan);

	internal static DeviceOperationSpec DiscardChanges(string? plan) => Write(DISCARD_CHANGES, "netconf discard-changes candidate", plan);

	internal static DeviceOperationSpec CopyConfig(NetConfDatastore source, NetConfDatastore destination, string? plan) =>
		Write(COPY_CONFIG, new DeviceWriteIntent
		{
			Kind = destination == NetConfDatastore.Startup ? WriteKind.Save : WriteKind.Operation,
			Text = $"netconf copy-config {source.ElementName()} {destination.ElementName()}",
		}, plan);

	internal static DeviceOperationSpec DeleteConfig(string? plan) => Write(DELETE_CONFIG, "netconf delete-config startup", plan);

	internal static DeviceOperationSpec Validate(NetConfDatastore source, string? plan) => Write(VALIDATE, $"netconf validate {source.ElementName()}", plan);

	internal static DeviceOperationSpec Lock(NetConfDatastore datastore) => Write(LOCK, $"netconf lock {datastore.ElementName()}", plan: null);

	internal static DeviceOperationSpec Unlock(NetConfDatastore datastore) => Write(UNLOCK, $"netconf unlock {datastore.ElementName()}", plan: null);

	internal static DeviceOperationSpec EditConfig(NetConfEditRequest request, NetConfEdit edit, string? plan) =>
		Write(EDIT_CONFIG, new DeviceWriteIntent { Kind = WriteKind.Operation, Text = NetConfIntentText.Edit(request.Target, edit.Names) }, plan) with { ItemCount = edit.Operations };

	internal static DeviceOperationSpec Commit(TimeSpan? confirmTimeout) => Write(COMMIT, CommitIntent(confirmTimeout), plan: null);

	private static DeviceWriteIntent CommitIntent(TimeSpan? confirmTimeout) => new()
	{
		Kind = WriteKind.Commit,
		Text = NetConfIntentText.Commit(confirmTimeout),
		Commit = new() { Confirmed = confirmTimeout is not null, ConfirmDelay = confirmTimeout },
	};

	private static DeviceOperationSpec Write(string name, string intent, string? plan) => Write(name, new DeviceWriteIntent { Kind = WriteKind.Operation, Text = intent }, plan);

	private static DeviceOperationSpec Write(string name, DeviceWriteIntent intent, string? plan) =>
		new() { Name = name, Access = DeviceOperationAccess.Write, Writes = [intent], DryRun = plan is not null, PlannedText = plan };

	private static DeviceOperationSpec Read(string name, string summary) => new() { Name = name, Access = DeviceOperationAccess.Read, Summary = summary };
}
