// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;
using System.Xml;

namespace GoldBull.NetTiller.Protocol.NetConf;

/// <content>The operations that change a datastore or a session (RFC 6241 sections 7.2 to 7.6, 7.9 and 8).</content>
internal sealed partial class NetConfSession
{
	/// <summary>Gets the locks that the session holds.</summary>
	internal NetConfLockTracker Locks { get; } = new();

	internal async Task<NetConfResult> LockAsync(NetConfDatastore datastore, Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, datastore);
		NetConfResult result = await ChangeAsync("lock", writer => Target(writer, "lock", datastore), writing, mayHaveApplied: false, cancellationToken).ConfigureAwait(false);
		Locks.Add(datastore);
		return result;
	}

	internal async Task<NetConfResult> UnlockAsync(NetConfDatastore datastore, Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, datastore);
		NetConfResult result = await ChangeAsync("unlock", writer => Target(writer, "unlock", datastore), writing, mayHaveApplied: false, cancellationToken).ConfigureAwait(false);
		Locks.Remove(datastore);
		return result;
	}

	/// <summary>Sends <c>edit-config</c>. A refused edit of running without rollback may have applied a part.</summary>
	internal async Task<NetConfResult> EditConfigAsync(NetConfEditRequest request, NetConfEdit edit, Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireEdit(Capabilities, request);
		return await ChangeAsync(
			"edit-config",
			writer => NetConfEditBuilder.Write(writer, request, edit),
			writing,
			mayHaveApplied: request.Target == NetConfDatastore.Running && request.ErrorOption != NetConfErrorOption.RollbackOnError,
			cancellationToken).ConfigureAwait(false);
	}

	internal async Task<NetConfResult> ValidateAsync(NetConfDatastore source, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireValidate(Capabilities);
		NetConfCapabilityGate.RequireDatastore(Capabilities, source);
		return await ChangeAsync(
			"validate",
			writer =>
			{
				writer.WriteStartElement("validate", NetConfNamespaces.BASE);
				Wrapped(writer, "source", source);
				writer.WriteEndElement();
			},
			writing: null,
			mayHaveApplied: false,
			cancellationToken).ConfigureAwait(false);
	}

	internal async Task<NetConfResult> DiscardChangesAsync(Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, NetConfDatastore.Candidate);
		return await ChangeAsync("discard-changes", static writer => WriteElement(writer, "discard-changes"), writing, mayHaveApplied: false, cancellationToken).ConfigureAwait(false);
	}

	internal async Task<NetConfResult> CopyConfigAsync(NetConfDatastore source, NetConfDatastore destination, Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, source);
		if (destination == NetConfDatastore.Running)
		{
			// Section 7.3 and 8.2: running is replaced only on a device that lets it be written.
			NetConfCapabilityGate.RequireEdit(Capabilities, new() { ConfigXml = string.Empty, Target = destination });
		}
		else
		{
			NetConfCapabilityGate.RequireDatastore(Capabilities, destination);
		}

		return await ChangeAsync(
			"copy-config",
			writer =>
			{
				writer.WriteStartElement("copy-config", NetConfNamespaces.BASE);
				Wrapped(writer, "target", destination);
				Wrapped(writer, "source", source);
				writer.WriteEndElement();
			},
			writing,
			mayHaveApplied: false,
			cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Deletes the startup datastore, the one that <c>delete-config</c> reaches (section 7.4).</summary>
	internal async Task<NetConfResult> DeleteConfigAsync(Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, NetConfDatastore.Startup);
		return await ChangeAsync("delete-config", static writer => Target(writer, "delete-config", NetConfDatastore.Startup), writing, mayHaveApplied: false, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Sends <c>commit</c> (sections 8.3.4.1 and 8.4.5.1).</summary>
	internal async Task<NetConfResult> CommitAsync(NetConfCommit commit, Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireDatastore(Capabilities, NetConfDatastore.Candidate);
		if (commit != default)
		{
			NetConfCapabilityGate.RequireConfirmedCommit(Capabilities);
		}

		return await ChangeAsync(
			"commit",
			writer =>
			{
				writer.WriteStartElement("commit", NetConfNamespaces.BASE);
				if (commit.ConfirmTimeout is { } timeout)
				{
					WriteElement(writer, "confirmed");
					writer.WriteElementString("confirm-timeout", NetConfNamespaces.BASE, ((long)timeout.TotalSeconds).ToString(CultureInfo.InvariantCulture));
				}

				if (commit.Persist is { } persist)
				{
					writer.WriteElementString("persist", NetConfNamespaces.BASE, persist);
				}

				if (commit.PersistId is { } persistId)
				{
					writer.WriteElementString("persist-id", NetConfNamespaces.BASE, persistId);
				}

				writer.WriteEndElement();
			},
			writing,
			mayHaveApplied: false,
			cancellationToken).ConfigureAwait(false);
	}

	internal async Task<NetConfResult> CancelCommitAsync(string persistId, Action? writing = null, CancellationToken cancellationToken = default)
	{
		NetConfCapabilityGate.RequireConfirmedCommit(Capabilities);
		return await ChangeAsync(
			"cancel-commit",
			writer =>
			{
				writer.WriteStartElement("cancel-commit", NetConfNamespaces.BASE);
				writer.WriteElementString("persist-id", NetConfNamespaces.BASE, persistId);
				writer.WriteEndElement();
			},
			writing,
			mayHaveApplied: false,
			cancellationToken).ConfigureAwait(false);
	}

	internal Task<NetConfResult> KillSessionAsync(uint sessionId, CancellationToken cancellationToken = default) => KillSessionAsync(sessionId, writing: null, cancellationToken);

	/// <summary>Ends another session (section 7.9).</summary>
	internal async Task<NetConfResult> KillSessionAsync(uint sessionId, Action? writing, CancellationToken cancellationToken = default)
	{
		ArgumentOutOfRangeException.ThrowIfZero(sessionId);
		return await ChangeAsync(
			"kill-session",
			writer =>
			{
				writer.WriteStartElement("kill-session", NetConfNamespaces.BASE);
				writer.WriteElementString("session-id", NetConfNamespaces.BASE, sessionId.ToString(CultureInfo.InvariantCulture));
				writer.WriteEndElement();
			},
			writing,
			mayHaveApplied: false,
			cancellationToken).ConfigureAwait(false);
	}

	private static void Wrapped(XmlWriter writer, string parameter, NetConfDatastore datastore)
	{
		writer.WriteStartElement(parameter, NetConfNamespaces.BASE);
		WriteElement(writer, datastore.ElementName());
		writer.WriteEndElement();
	}

	private static void Target(XmlWriter writer, string operation, NetConfDatastore datastore)
	{
		writer.WriteStartElement(operation, NetConfNamespaces.BASE);
		Wrapped(writer, "target", datastore);
		writer.WriteEndElement();
	}

	// An operation whose success is ok.
	private async Task<NetConfResult> ChangeAsync(string what, Action<XmlWriter> operation, Action? writing, bool mayHaveApplied, CancellationToken cancellationToken)
	{
		NetConfReply reply = await SendRpcAsync(operation, writing is not null, writing, cancellationToken).ConfigureAwait(false);
		if (reply.Errors.Any(static error => error.Severity == NetConfErrorSeverity.Error))
		{
			throw NetConfErrorMapper.Map(reply.Errors, what, mayHaveApplied);
		}

		if (!reply.Ok && reply.Errors.Count == 0)
		{
			await BreakAsync().ConfigureAwait(false);
			throw new DeviceProtocolException($"The reply of the NETCONF server to {what} holds neither ok nor an error.");
		}

		return new() { Errors = reply.Errors };
	}
}

/// <summary>The parameters of a <c>commit</c>; the default is a plain one.</summary>
/// <param name="ConfirmTimeout">The timeout of a confirmed commit.</param>
/// <param name="Persist">The token to persist it with.</param>
/// <param name="PersistId">The token of the commit that is followed up.</param>
internal readonly record struct NetConfCommit(TimeSpan? ConfirmTimeout = null, string? Persist = null, string? PersistId = null);
