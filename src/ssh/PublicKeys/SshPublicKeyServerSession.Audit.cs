// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Audit;
using GoldBull.Ssh.Protocol.Keys;
using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <content>The audit events of the requests that add or remove.</content>
/// <remarks>
/// <para>
/// A change is recorded before it is made and is not made when the event cannot be taken. A request that is refused or
/// fails is recorded with its status, also when it follows the record of the attempt.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
internal sealed partial class SshPublicKeyServerSession
{
	// The event of the request being answered; null for one that changes nothing.
	private SshAuditEvent? _change;

	private async Task<SshPublicKeyStatus> AnswerAsync(byte[] packet, List<ArrayBufferWriter<byte>> answer, CancellationToken cancellationToken)
	{
		_change = ChangeOf(packet);
		SshPublicKeyStatus status = await DispatchAsync(packet, answer, cancellationToken).ConfigureAwait(false);

		if (status != SshPublicKeyStatus.Success && audit is not null && _change is not null)
		{
			SshAuditEvent refused = _change with
			{
				Outcome = status is SshPublicKeyStatus.AccessDenied or SshPublicKeyStatus.ActionNotAuthorized
					or SshPublicKeyStatus.StorageExceeded or SshPublicKeyStatus.CannotCreateNamespace
					? SshAuditOutcome.Denied
					: SshAuditOutcome.Failure,
				Properties = new Dictionary<string, string>(StringComparer.Ordinal) { ["status"] = status.ToString() },
			};
			_ = await audit.RecordAsync(refused, cancellationToken).ConfigureAwait(false);
		}

		return status;
	}

	private static SshAuditEvent? ChangeOf(ReadOnlySpan<byte> packet)
	{
		string name;

		try
		{
			name = new SshDataReader(packet).ReadName();
		}
		catch (SshException)
		{
			return null;
		}

		return name is SshPublicKeyWireNames.ADD or SshPublicKeyWireNames.REMOVE
			or SshPublicKeyWireNames.ADD_CERTIFICATE or SshPublicKeyWireNames.REMOVE_CERTIFICATE
			? new SshAuditEvent { Type = SshAuditEventTypes.AUTHORIZED_KEY, Time = default, Outcome = SshAuditOutcome.Success, Action = name }
			: null;
	}

	// Adds what only a request that could be read says: the fingerprint and a namespace that can be one.
	private void Describe(SshPublicKeyRequest request)
	{
		if (_change is null || request.Blob.Length == 0)
		{
			return;
		}

		_ = TryTakeNamespace([.. request.Attributes], out string? certificateNamespace);
		ReadOnlyMemory<byte> input = KeyType(request.Format) is { } type && type.IsValidPublicKey(request.Blob)
			? type.GetFingerprintInput(new SshPublicKey { KeyType = type.Name, Blob = request.Blob })
			: request.Blob;
		_change = _change with { KeyFingerprint = SshFingerprint.Sha256(input.Span), Target = certificateNamespace };
	}

	private async ValueTask<bool> TryRecordChangeAsync(CancellationToken cancellationToken) =>
		audit is null || _change is null || await audit.RecordAsync(_change, cancellationToken).ConfigureAwait(false);
}
