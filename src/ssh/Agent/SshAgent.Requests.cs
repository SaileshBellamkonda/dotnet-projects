// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Text;

using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Agent;

/// <summary>
/// What the agent does for each request.
/// </summary>
/// <remarks>
/// <para>
/// Specification: RFC 9987 sections 5.2, 5.4, 5.5, 5.6, 5.7 and 5.8.
/// </para>
/// </remarks>
public sealed partial class SshAgent
{
	private const string DSA = "ssh-dss";

	// The reply that says only whether the request was done.
	private static byte[] Done(bool done) => [done ? SshAgentMessages.SUCCESS : SshAgentMessages.FAILURE];

	private static void Finish(SshDataReader reader)
	{
		if (reader.Remaining > 0)
		{
			throw new SshException("The request is longer than its fields.");
		}
	}

	private static ReadOnlyMemory<byte> Take(ReadOnlyMemory<byte> contents, ref SshDataReader reader)
	{
		int length = reader.ReadString().Length;

		return contents.Slice(contents.Length - reader.Remaining - length, length);
	}

	private static ReadOnlyMemory<byte> Only(ReadOnlyMemory<byte> contents)
	{
		SshDataReader reader = new(contents.Span);
		ReadOnlyMemory<byte> value = Take(contents, ref reader);
		Finish(reader);

		return value;
	}

	// A constraint the agent does not know refuses the whole request, so that no key is held under less than was asked.
	private static (TimeSpan? Lifetime, bool Confirm) ReadConstraints(ref SshDataReader reader)
	{
		TimeSpan? lifetime = null;
		bool confirm = false;

		while (reader.Remaining > 0)
		{
			switch (reader.ReadByte())
			{
				case SshAgentMessages.CONSTRAIN_LIFETIME:
					lifetime = TimeSpan.FromSeconds(reader.ReadUInt32());
					break;
				case SshAgentMessages.CONSTRAIN_CONFIRM:
					confirm = true;
					break;
				default:
					throw new SshException("The request has a constraint the agent does not know.");
			}
		}

		return (lifetime, confirm);
	}

	private static (ReadOnlyMemory<byte> Blob, ReadOnlyMemory<byte> Data, uint Flags) ReadSignRequest(ReadOnlyMemory<byte> contents)
	{
		SshDataReader reader = new(contents.Span);
		ReadOnlyMemory<byte> blob = Take(contents, ref reader);
		ReadOnlyMemory<byte> data = Take(contents, ref reader);
		uint flags = reader.ReadUInt32();
		Finish(reader);

		return (blob, data, flags);
	}

	private static (string Library, ReadOnlyMemory<byte> Pin, TimeSpan? Lifetime, bool Confirm) ReadTokenRequest(
		ReadOnlyMemory<byte> contents,
		bool constrained)
	{
		SshDataReader reader = new(contents.Span);
		string library = reader.ReadText();
		ReadOnlyMemory<byte> pin = Take(contents, ref reader);
		(TimeSpan? lifetime, bool confirm) = constrained ? ReadConstraints(ref reader) : default;
		Finish(reader);

		return (library, pin, lifetime, confirm);
	}

	private static (string Name, ReadOnlyMemory<byte> Data) ReadExtensionRequest(ReadOnlyMemory<byte> contents)
	{
		SshDataReader reader = new(contents.Span);
		string name = reader.ReadName();

		return (name, contents[^reader.Remaining..]);
	}

	private static byte[] ExtensionReply(string name, ReadOnlySpan<byte> contents)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteByte(SshAgentMessages.EXTENSION_RESPONSE);
		writer.WriteString(name);
		buffer.Write(contents);

		return buffer.WrittenSpan.ToArray();
	}

	private static byte[] ListReply(IReadOnlyList<(ReadOnlyMemory<byte> Blob, byte[] Comment)> keys)
	{
		ArrayBufferWriter<byte> buffer = new();
		SshDataWriter writer = new(buffer);
		writer.WriteByte(SshAgentMessages.IDENTITIES_ANSWER);
		writer.WriteUInt32((uint)keys.Count);

		foreach ((ReadOnlyMemory<byte> blob, byte[] comment) in keys)
		{
			writer.WriteString(blob.Span);
			writer.WriteString(comment);
		}

		return buffer.WrittenSpan.ToArray();
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops a request is answered with failure.")]
	private async ValueTask<byte[]> AnswerAsync(byte[] request, CancellationToken cancellationToken)
	{
		byte type = request[0];
		ReadOnlyMemory<byte> contents = request.AsMemory(1);

		try
		{
			return type switch
			{
				SshAgentMessages.REQUEST_IDENTITIES when contents.IsEmpty => await ListAsync().ConfigureAwait(false),
				SshAgentMessages.SIGN_REQUEST => await SignAsync(contents, cancellationToken).ConfigureAwait(false),
				SshAgentMessages.ADD_IDENTITY => await AddAsync(contents, constrained: false).ConfigureAwait(false),
				SshAgentMessages.ADD_ID_CONSTRAINED => await AddAsync(contents, constrained: true).ConfigureAwait(false),
				SshAgentMessages.REMOVE_IDENTITY => Done(await _keys.RemoveAsync(Only(contents)).ConfigureAwait(false)),
				SshAgentMessages.REMOVE_ALL_IDENTITIES when contents.IsEmpty => await RemoveAllAsync().ConfigureAwait(false),
				SshAgentMessages.ADD_SMARTCARD_KEY => await AddTokenKeysAsync(contents, constrained: false, cancellationToken).ConfigureAwait(false),
				SshAgentMessages.ADD_SMARTCARD_KEY_CONSTRAINED => await AddTokenKeysAsync(contents, constrained: true, cancellationToken).ConfigureAwait(false),
				SshAgentMessages.REMOVE_SMARTCARD_KEY => Done(
					await _keys.RemoveLibraryAsync(ReadTokenRequest(contents, constrained: false).Library).ConfigureAwait(false)),
				SshAgentMessages.LOCK => Done(await _passphrase.LockAsync(Only(contents), cancellationToken).ConfigureAwait(false)),
				SshAgentMessages.UNLOCK => Done(await _passphrase.UnlockAsync(Only(contents), cancellationToken).ConfigureAwait(false)),
				SshAgentMessages.EXTENSION => await ExtendAsync(contents, cancellationToken).ConfigureAwait(false),
				_ => Done(false),
			};
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			string errorType = exception.GetType().Name;
			SshAgentLog.RequestFailed(_logger, type, errorType);

			return Done(false);
		}
	}

	private async ValueTask<byte[]> ListAsync() =>
		// Gap KEY-G9.
		ListReply(_passphrase.IsLocked ? [] : await _keys.ListAsync().ConfigureAwait(false));

	private async ValueTask<byte[]> RemoveAllAsync()
	{
		_ = await _keys.RemoveAllAsync().ConfigureAwait(false);

		return Done(true);
	}

	private async ValueTask<byte[]> AddAsync(ReadOnlyMemory<byte> contents, bool constrained)
	{
		// Gap KEY-G20.
		if (_passphrase.IsLocked)
		{
			return Done(false);
		}

		SshAgentKey key = ReadKey(contents.Span, constrained);

		if (!await _keys.AddAsync(key).ConfigureAwait(false))
		{
			return Done(false);
		}

		if (_logger.IsEnabled(LogLevel.Debug))
		{
			string fingerprint = Fingerprint(key.Signer.PublicKey);
			string comment = Shown(key.Comment);
			SshAgentLog.KeyAdded(_logger, _redactors, fingerprint, comment);
		}

		return Done(true);
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Disposed on failure; else the entry owns it.")]
	private SshAgentKey ReadKey(ReadOnlySpan<byte> contents, bool constrained)
	{
		SshDataReader reader = new(contents);
		string type = reader.ReadName();

		if (!_registry.KeyTypes.TryGet(type, out ISshKeyType? keyType))
		{
			throw new SshKeyException("The key type is not known.") { Failure = SshKeyFailure.Unsupported };
		}

		ReadOnlySpan<byte> fields = contents[^reader.Remaining..];
		ISshPrivateKey key = keyType.ImportAgentPrivateKey(fields, out int used);
		bool read = false;

		try
		{
			SshDataReader rest = new(fields[used..]);
			byte[] comment = rest.ReadString().ToArray();
			(TimeSpan? lifetime, bool confirm) = constrained ? ReadConstraints(ref rest) : default;
			Finish(rest);
			read = true;

			return new SshAgentKey(key, comment) { Lifetime = lifetime, Confirm = confirm };
		}
		finally
		{
			if (!read)
			{
				key.Dispose();
			}
		}
	}

	private async ValueTask<byte[]> SignAsync(ReadOnlyMemory<byte> contents, CancellationToken cancellationToken)
	{
		(ReadOnlyMemory<byte> blob, ReadOnlyMemory<byte> data, uint flags) = ReadSignRequest(contents);

		if (_passphrase.IsLocked || await _keys.BorrowAsync(blob).ConfigureAwait(false) is not { } key)
		{
			return Done(false);
		}

		try
		{
			if (Algorithm(key.Signer, flags) is not { } algorithm
				|| (key.Confirm && !await ConfirmAsync(key, cancellationToken).ConfigureAwait(false)))
			{
				return Done(false);
			}

			// The user may have taken long, in which the agent was locked or the key removed or expired.
			if (_passphrase.IsLocked || key.Removed)
			{
				return Done(false);
			}

			ReadOnlyMemory<byte> signature = await key.Signer.SignAsync(algorithm, data, cancellationToken).ConfigureAwait(false);

			return SshAgentFrames.Message(SshAgentMessages.SIGN_RESPONSE, signature.Span);
		}
		finally
		{
			_ = await _keys.ReturnAsync(key).ConfigureAwait(false);
		}
	}

	// The signature algorithm of the request, or null when the key or the settings do not sign that way.
	private string? Algorithm(ISshSigner signer, uint flags)
	{
		string keyType = signer.PublicKey.KeyType;
		bool rsa = SshAgentAlgorithms.IsRsa(keyType);
		// Gap KEY-G19.
		string? name = flags switch
		{
			// Without a flag an RSA key signs with SHA-1, under the name of its type.
			0 => rsa ? keyType : signer.Algorithms[0],
			SshAgentMessages.RSA_SHA2_256_FLAG when rsa => SshAgentAlgorithms.Named("rsa-sha2-256", keyType),
			SshAgentMessages.RSA_SHA2_512_FLAG when rsa => SshAgentAlgorithms.Named("rsa-sha2-512", keyType),
			_ => null,
		};

		// For RSA and DSA keys the registry also has to know the algorithm: ssh-rsa and ssh-dss are off unless added.
		return name is not null
			&& signer.Algorithms.Contains(name, StringComparer.Ordinal)
			&& ((!rsa && keyType != DSA) || _registry.PublicKeyAlgorithms.TryGet(name, out _))
				? name
				: null;
	}

	private async ValueTask<bool> ConfirmAsync(SshAgentKey key, CancellationToken cancellationToken)
	{
		if (_confirmation is null)
		{
			return false;
		}

		string fingerprint = Fingerprint(key.Signer.PublicKey);
		string comment = Shown(key.Comment);
		SshAgentConfirmationRequest request = new()
		{
			Prompt = $"Allow a signature with the key {fingerprint} ({comment})?",
			PublicKey = key.Signer.PublicKey,
		};

		bool allowed = await _confirmation.ConfirmAsync(request, cancellationToken).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
		SshAgentLog.Confirmed(_logger, _redactors, fingerprint, comment, allowed);

		return allowed;
	}

	private string Fingerprint(SshPublicKey key) => SshFingerprint.Sha256(
		(_registry.KeyTypes.TryGet(key.KeyType, out ISshKeyType? type) ? type.GetFingerprintInput(key) : key.Blob).Span);

	// A comment is text of whoever added the key: it must not act on the terminal or the log that shows it.
	private static string Shown(byte[] comment) => SshPeerText.ForLog(Encoding.UTF8.GetString(comment));

	private async ValueTask<byte[]> AddTokenKeysAsync(ReadOnlyMemory<byte> contents, bool constrained, CancellationToken cancellationToken)
	{
		(string library, ReadOnlyMemory<byte> pin, TimeSpan? lifetime, bool confirm) = ReadTokenRequest(contents, constrained);

		// Only a library the owner of the agent named is used: a client cannot make the agent load one.
		if (_passphrase.IsLocked || !_tokenProviders.TryGetValue(library, out ISshAgentTokenProvider? provider))
		{
			return Done(false);
		}

		char[] characters = GC.AllocateArray<char>(Encoding.UTF8.GetCharCount(pin.Span), pinned: true);
		IReadOnlyList<ISshSigner> signers;

		try
		{
			_ = Encoding.UTF8.GetChars(pin.Span, characters);
			signers = await provider.LoadAsync(characters, cancellationToken).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			Array.Clear(characters);
		}

		bool added = false;

		foreach (ISshSigner signer in signers)
		{
			SshAgentKey key = new(signer, Encoding.UTF8.GetBytes(library)) { Library = library, Lifetime = lifetime, Confirm = confirm };
			added |= await _keys.AddAsync(key, take: !_passphrase.IsLocked).ConfigureAwait(false);
		}

		return Done(added);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Whatever stops an extension is answered with its failure.")]
	private async ValueTask<byte[]> ExtendAsync(ReadOnlyMemory<byte> contents, CancellationToken cancellationToken)
	{
		(string name, ReadOnlyMemory<byte> data) = ReadExtensionRequest(contents);

		if (name == SshAgentMessages.QUERY)
		{
			return data.IsEmpty ? QueryReply() : Done(false);
		}

		if (!_extensions.TryGetValue(name, out ISshAgentExtension? extension))
		{
			return Done(false);
		}

		try
		{
			ReadOnlyMemory<byte>? reply = await extension.HandleAsync(data, cancellationToken).AsTask().WaitAsync(cancellationToken).ConfigureAwait(false);

			return reply is { } value ? ExtensionReply(name, value.Span) : Done(true);
		}
		catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
		{
			string errorType = exception.GetType().Name;
			SshAgentLog.RequestFailed(_logger, SshAgentMessages.EXTENSION, errorType);

			return [SshAgentMessages.EXTENSION_FAILURE];
		}
	}

	private byte[] QueryReply()
	{
		ArrayBufferWriter<byte> names = new();
		SshDataWriter writer = new(names);

		foreach (string name in _extensions.Keys.Append(SshAgentMessages.QUERY))
		{
			writer.WriteString(name);
		}

		return ExtensionReply(SshAgentMessages.QUERY, names.WrittenSpan);
	}
}
