// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;

using GoldBull.Ssh.Protocol.Packets;

namespace GoldBull.Ssh.PublicKeys;

/// <content>The requests for public keys.</content>
/// <remarks>
/// <para>
/// Specification: RFC 4819 section 4; RFC 7076 section 5.
/// </para>
/// </remarks>
internal sealed partial class SshPublicKeyOperations
{
	private async Task<SshPublicKeyStatus> AddAsync(SshPublicKeyRequest request, CancellationToken cancellationToken)
	{
		List<SshAuthorizedKeyOption> attributes = request.Attributes;

		if (!TryTakeNamespace(attributes, out string? certificateNamespace))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		// Gap KEY-G26.
		if (attributes.Any(attribute => attribute.IsCritical && !options.Attributes.Any(support => support.Name == attribute.Name)))
		{
			return SshPublicKeyStatus.AttributeNotSupported;
		}

		if (!CommentLanguagesFollow(attributes))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		if (KeyType(request.Format) is not { } type || !type.IsValidPublicKey(request.Blob))
		{
			return SshPublicKeyStatus.KeyNotSupported;
		}

		// The store holds the keys that log in, so a key of another namespace must not get there.
		if (certificateNamespace is not (null or SshPublicKeySubsystemNames.DEFAULT_NAMESPACE))
		{
			return await NamespaceExistsAsync(certificateNamespace, cancellationToken).ConfigureAwait(false)
				? SshPublicKeyStatus.ActionNotAuthorized
				: SshPublicKeyStatus.CannotCreateNamespace;
		}

		if (!TryApplyCompulsory(attributes))
		{
			return SshPublicKeyStatus.AccessDenied;
		}

		SshPublicKey key = new() { KeyType = type.Name, Blob = request.Blob };
		using IDisposable gate = await gates.EnterAsync(userName, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<SshAuthorizedKey> stored = await keys.FindAsync(userName, cancellationToken).ConfigureAwait(false);
		SshAuthorizedKey[] same = [.. stored.Where(entry => IsSame(entry.Key, key))];

		if (same.Length > 0)
		{
			if (!request.Overwrite)
			{
				return SshPublicKeyStatus.KeyAlreadyPresent;
			}

			foreach (SshAuthorizedKey entry in same)
			{
				if (!await CanChangeAsync(entry, cancellationToken).ConfigureAwait(false))
				{
					return SshPublicKeyStatus.AccessDenied;
				}
			}
		}
		else if (stored.Count >= options.MaximumKeysPerUser)
		{
			return SshPublicKeyStatus.StorageExceeded;
		}

		// A replaced key keeps its time limit: nothing a client sends says it may last longer.
		SshAuthorizedKey added = new() { Key = key, Options = attributes, Owner = userName, Expires = same.Min(static entry => entry.Expires) };

		if (!await TryRecordChangeAsync(cancellationToken).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		await keys.AddAsync(userName, added, cancellationToken).ConfigureAwait(false);

		return SshPublicKeyStatus.Success;
	}

	private async Task<SshPublicKeyStatus> RemoveAsync(SshPublicKeyRequest request, CancellationToken cancellationToken)
	{
		if (!TryTakeNamespace(request.Attributes, out string? certificateNamespace))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		// Gap KEY-G7.
		if (request.Attributes.Any(static attribute => attribute.IsCritical))
		{
			return SshPublicKeyStatus.AttributeNotSupported;
		}

		if (certificateNamespace is not (null or SshPublicKeySubsystemNames.DEFAULT_NAMESPACE))
		{
			return SshPublicKeyStatus.KeyNotFound;
		}

		using IDisposable gate = await gates.EnterAsync(userName, cancellationToken).ConfigureAwait(false);
		IReadOnlyList<SshAuthorizedKey> stored = await keys.FindAsync(userName, cancellationToken).ConfigureAwait(false);
		SshAuthorizedKey[] same = [.. stored.Where(entry => entry.Key.Blob.Span.SequenceEqual(request.Blob))];

		if (same.Length == 0)
		{
			return SshPublicKeyStatus.KeyNotFound;
		}

		foreach (SshAuthorizedKey entry in same)
		{
			if (!await CanChangeAsync(entry, cancellationToken).ConfigureAwait(false))
			{
				return SshPublicKeyStatus.AccessDenied;
			}
		}

		if (!await TryRecordChangeAsync(cancellationToken).ConfigureAwait(false))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		return await keys.RemoveAsync(userName, same[0].Key, cancellationToken).ConfigureAwait(false)
			? SshPublicKeyStatus.Success
			: SshPublicKeyStatus.KeyNotFound;
	}

	private async Task<SshPublicKeyStatus> ListAsync(SshPublicKeyRequest request, List<ArrayBufferWriter<byte>> answer, CancellationToken cancellationToken)
	{
		if (!TryTakeNamespace(request.Attributes, out string? certificateNamespace))
		{
			return SshPublicKeyStatus.GeneralFailure;
		}

		if (request.Attributes.Any(static attribute => attribute.IsCritical))
		{
			return SshPublicKeyStatus.AttributeNotSupported;
		}

		if (certificateNamespace is not (null or SshPublicKeySubsystemNames.DEFAULT_NAMESPACE))
		{
			return SshPublicKeyStatus.Success;
		}

		IReadOnlyList<SshAuthorizedKey> stored = await keys.FindAsync(userName, cancellationToken).ConfigureAwait(false);

		// A store may hold a key more than once, as a text file can; it is listed once, as the first entry has it.
		foreach (SshAuthorizedKey entry in stored.DistinctBy(static entry => Convert.ToBase64String(entry.Key.Blob.Span), StringComparer.Ordinal))
		{
			IEnumerable<SshAuthorizedKeyOption> attributes = entry.Options;

			// Version 3 names the namespace of each key.
			if (_version >= 3)
			{
				attributes = attributes.Where(static attribute => attribute.Name != SshPublicKeyWireNames.NAMESPACE)
					.Append(new SshAuthorizedKeyOption(SshPublicKeyWireNames.NAMESPACE, SshPublicKeySubsystemNames.DEFAULT_NAMESPACE, false));
			}

			answer.Add(Entry(SshPublicKeyWireNames.PUBLIC_KEY, entry.Key.KeyType, entry.Key.Blob.Span, [.. attributes]));
		}

		return SshPublicKeyStatus.Success;
	}

	private SshPublicKeyStatus ListAttributes(List<ArrayBufferWriter<byte>> answer)
	{
		foreach (SshPublicKeyAttributeSupport support in options.Attributes)
		{
			ArrayBufferWriter<byte> packet = SshPublicKeyPackets.Start(SshPublicKeyWireNames.ATTRIBUTE);
			SshDataWriter writer = new(packet);
			writer.WriteString(support.Name);
			writer.WriteBoolean(support.IsCompulsory);
			answer.Add(packet);
		}

		return SshPublicKeyStatus.Success;
	}

	private static ArrayBufferWriter<byte> Entry(string name, string format, ReadOnlySpan<byte> blob, IReadOnlyList<SshAuthorizedKeyOption> attributes)
	{
		ArrayBufferWriter<byte> packet = SshPublicKeyPackets.Start(name);
		SshDataWriter writer = new(packet);
		writer.WriteString(format);
		writer.WriteString(blob);
		writer.WriteUInt32((uint)attributes.Count);

		foreach (SshAuthorizedKeyOption attribute in attributes)
		{
			writer.WriteString(attribute.Name);
			writer.WriteString(attribute.Value);
		}

		return packet;
	}

	private static bool IsSame(SshPublicKey first, SshPublicKey second) => first.Blob.Span.SequenceEqual(second.Blob.Span);

	// A request names a key type or one of its signature algorithms.
	private ISshKeyType? KeyType(string name)
	{
		if (registry.KeyTypes.TryGet(name, out ISshKeyType? type))
		{
			return type;
		}

		return registry.PublicKeyAlgorithms.TryGet(name, out ISshPublicKeyAlgorithm? algorithm) && registry.KeyTypes.TryGet(algorithm.KeyType, out type)
			? type
			: null;
	}

	// A compulsory refusal replaces what the client sent with the empty value, which refuses all of its kind. The server
	// has no value of its own for any other attribute, so the client has to send that one.
	// Gap KEY-G27.
	private bool TryApplyCompulsory(List<SshAuthorizedKeyOption> attributes)
	{
		foreach (SshPublicKeyAttributeSupport support in options.Attributes.Where(static support => support.IsCompulsory))
		{
			if (SshPublicKeyWireNames.Refusals.Contains(support.Name))
			{
				attributes.RemoveAll(attribute => attribute.Name == support.Name);
				attributes.Add(new SshAuthorizedKeyOption(support.Name, string.Empty, true));
			}
			else if (!attributes.Any(attribute => attribute.Name == support.Name))
			{
				return false;
			}
		}

		return true;
	}
}
