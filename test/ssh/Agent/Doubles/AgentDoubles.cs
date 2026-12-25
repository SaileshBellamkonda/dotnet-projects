// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>A user who answers as <see cref="Answer"/> says and keeps every question.</summary>
internal sealed class ConfirmationDouble(bool answer = true) : ISshAgentConfirmation
{
	/// <summary>Gets or sets the answer; a task that completes later keeps the user thinking.</summary>
	public Task<bool> Answer { get; set; } = Task.FromResult(answer);

	public ConcurrentQueue<SshAgentConfirmationRequest> Asked { get; } = new();

	public async ValueTask<bool> ConfirmAsync(SshAgentConfirmationRequest request, CancellationToken cancellationToken = default)
	{
		Asked.Enqueue(request);

		return await Answer.WaitAsync(cancellationToken).ConfigureAwait(false);
	}
}

/// <summary>An extension that answers with what <paramref name="answer"/> returns.</summary>
internal sealed class ExtensionDouble(string name, Func<byte[], byte[]?>? answer = null) : ISshAgentExtension
{
	public string Name => name;

	public ValueTask<ReadOnlyMemory<byte>?> HandleAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		byte[]? reply = answer?.Invoke(data.ToArray());

		return ValueTask.FromResult(reply is null ? (ReadOnlyMemory<byte>?)null : reply);
	}
}

/// <summary>A token library with the keys a test gives it.</summary>
internal sealed class TokenDouble(string library, params ISshSigner[] keys) : ISshAgentTokenProvider
{
	public string Library => library;

	public int Loads { get; private set; }

	public ValueTask<IReadOnlyList<ISshSigner>> LoadAsync(ReadOnlyMemory<char> pin, CancellationToken cancellationToken = default)
	{
		Loads++;

		return ValueTask.FromResult<IReadOnlyList<ISshSigner>>(keys);
	}
}

/// <summary>A platform on which the access to a file cannot be limited.</summary>
internal sealed class RefusingAccessControl : ISshAgentAccessControl
{
	public void LimitToOwner(string path) => throw new UnauthorizedAccessException("The rights cannot be set.");
}

/// <summary>
/// A key type of a consumer. Its private form is one string, and its signature is that string backwards, so that a test
/// can tell what was signed with.
/// </summary>
internal sealed class PluginKeyType : ISshKeyType
{
	public const string NAME = "test-key@example.com";

	/// <summary>Gets the keys that were made, in order.</summary>
	public ConcurrentQueue<PluginKey> Keys { get; } = new();

	public string Name => NAME;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => true;

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => publicKey.Blob;

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => null;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The agent disposes the key it is given.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		PeerDataReader reader = new(data.ToArray());
		PluginKey key = new(reader.ReadString().ToArray());
		Keys.Enqueue(key);
		bytesRead = data.Length - reader.Remaining;

		return key;
	}

	/// <summary>Returns the contents of an add request for a key with the given secret.</summary>
	public static PeerDataWriter Add(string secret, string comment) => new PeerDataWriter().WriteString(NAME).WriteString(secret).WriteString(comment);

	/// <summary>Returns the public key blob of the key with the given secret.</summary>
	public static byte[] Blob(string secret) => new PeerDataWriter().WriteString(NAME).WriteString($"public of {secret}").ToArray();
}

/// <summary>The RSA key type of the libraries, whose keys count the signatures they compute.</summary>
internal sealed class CountingRsaKeyType : ISshKeyType
{
	private readonly SshRsaKeyType _inner = new();

	/// <summary>Gets the keys that were made from the agent protocol, in order.</summary>
	public ConcurrentQueue<CountingKey> Keys { get; } = new();

	public string Name => _inner.Name;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => _inner.IsValidPublicKey(blob);

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => _inner.GetFingerprintInput(publicKey);

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => _inner.ImportPkcs8PrivateKey(privateKeyInfo);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The agent disposes the key it is given.")]
	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead)
	{
		CountingKey key = new(_inner.ImportAgentPrivateKey(data, out bytesRead));
		Keys.Enqueue(key);

		return key;
	}
}

/// <summary>A key that counts the signatures another one computes for it.</summary>
internal sealed class CountingKey(ISshPrivateKey inner) : ISshPrivateKey
{
	public int Signatures { get; private set; }

	public SshPublicKey PublicKey => inner.PublicKey;

	public IReadOnlyList<string> Algorithms => inner.Algorithms;

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		Signatures++;

		return inner.SignAsync(algorithm, data, cancellationToken);
	}

	public Memory<byte> ExportPkcs8PrivateKey() => inner.ExportPkcs8PrivateKey();

	public Memory<byte> ExportAgentPrivateKey() => inner.ExportAgentPrivateKey();

	public void Dispose() => inner.Dispose();
}

/// <summary>A key of <see cref="PluginKeyType"/>. Disposing it clears the secret.</summary>
internal sealed class PluginKey(byte[] secret) : ISshPrivateKey
{
	public byte[] Secret => secret;

	public int Signatures { get; private set; }

	public SshPublicKey PublicKey { get; } = new() { KeyType = PluginKeyType.NAME, Blob = PluginKeyType.Blob(Encoding.UTF8.GetString(secret)) };

	public IReadOnlyList<string> Algorithms => [PluginKeyType.NAME];

	public ValueTask<ReadOnlyMemory<byte>> SignAsync(string algorithm, ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
	{
		Signatures++;
		byte[] signature = [.. secret];
		Array.Reverse(signature);

		return ValueTask.FromResult<ReadOnlyMemory<byte>>(new PeerDataWriter().WriteString(algorithm).WriteString(signature).ToArray());
	}

	public Memory<byte> ExportPkcs8PrivateKey() => throw new NotSupportedException("The key has no PKCS#8 form.");

	public Memory<byte> ExportAgentPrivateKey() => new PeerDataWriter().WriteString(secret).ToArray();

	public void Dispose() => Array.Clear(secret);
}
