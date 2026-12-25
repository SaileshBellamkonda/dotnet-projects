// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: RFC 4251 section 5 (the data types); the chain is GoldBull design.

using System.Buffers;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Security.Cryptography;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.Audit;

// The bytes of an event that its digest is taken over, in the order SshAuditChain documents.
internal static class SshAuditEncoding
{
	// A copy that nothing else can change: a plug-in may keep what it put in, and a sink may get the event much later.
	public static SshAuditEvent Snapshot(SshAuditEvent auditEvent)
	{
		if (auditEvent.Properties.Count == 0)
		{
			return auditEvent with { Properties = ReadOnlyDictionary<string, string>.Empty };
		}

		Dictionary<string, string> properties = new(StringComparer.Ordinal);

		foreach ((string name, string value) in auditEvent.Properties)
		{
			properties.Add(name, value ?? throw new ArgumentException($"The property '{name}' of an audit event has no value.", nameof(auditEvent)));
		}

		return auditEvent with { Properties = new ReadOnlyDictionary<string, string>(properties) };
	}

	public static byte[] Digest(SshAuditEvent auditEvent, ReadOnlySpan<byte> previous)
	{
		ArrayBufferWriter<byte> output = new();
		Write(new SshDataWriter(output), auditEvent);
		output.Write(previous);

		return SHA256.HashData(output.WrittenSpan);
	}

	private static void Write(SshDataWriter writer, SshAuditEvent auditEvent)
	{
		writer.WriteUInt64((ulong)auditEvent.Sequence);
		writer.WriteString(auditEvent.Type);
		writer.WriteString(auditEvent.Time.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));
		writer.WriteByte((byte)auditEvent.Outcome);
		Optional(writer, auditEvent.ConnectionId);
		Optional(writer, auditEvent.UserName);
		Optional(writer, auditEvent.RemoteEndPoint?.ToString());
		Optional(writer, auditEvent.LocalEndPoint?.ToString());
		Optional(writer, auditEvent.Method);
		Optional(writer, auditEvent.KeyFingerprint);
		Optional(writer, auditEvent.Action);
		Optional(writer, auditEvent.Target);
		writer.WriteBoolean(auditEvent.Algorithms is not null);

		if (auditEvent.Algorithms is { } algorithms)
		{
			writer.WriteString(algorithms.KeyExchange);
			writer.WriteString(algorithms.HostKey);
			writer.WriteString(algorithms.CipherClientToServer);
			writer.WriteString(algorithms.CipherServerToClient);
			Optional(writer, algorithms.MacClientToServer);
			Optional(writer, algorithms.MacServerToClient);
			writer.WriteString(algorithms.CompressionClientToServer);
			writer.WriteString(algorithms.CompressionServerToClient);
		}

		writer.WriteBoolean(auditEvent.DisconnectReason is not null);

		if (auditEvent.DisconnectReason is { } reason)
		{
			writer.WriteUInt32((uint)reason);
		}

		writer.WriteUInt32((uint)auditEvent.Properties.Count);

		foreach ((string name, string value) in auditEvent.Properties.OrderBy(static property => property.Key, StringComparer.Ordinal))
		{
			writer.WriteString(name);
			writer.WriteString(value);
		}
	}

	private static void Optional(SshDataWriter writer, string? value)
	{
		writer.WriteBoolean(value is not null);

		if (value is not null)
		{
			writer.WriteString(value);
		}
	}
}
