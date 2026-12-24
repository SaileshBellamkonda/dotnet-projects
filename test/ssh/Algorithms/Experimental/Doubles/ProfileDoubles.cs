// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Buffers;
using System.Collections.Concurrent;

using GoldBull.Ssh.Protocol.Packets;

#pragma warning disable GBSSH010 // The server order preference is one of the ways past the profile that are tried.

namespace GoldBull.Ssh.Algorithms.Experimental.Doubles;

// Implementations that only carry a name of the profile. A profile that judged by the name would take them.

/// <summary>A key exchange method under a name of the caller.</summary>
internal sealed class NamedKeyExchange(string name) : ISshKeyExchangeAlgorithm
{
	public string Name => name;

	public ISshHash Hash => SshSha2Hash.Sha384;

	public SshSharedSecretEncoding SharedSecretEncoding => SshSharedSecretEncoding.ByteString;

	public SshServerProof ServerProof => SshServerProof.HostSignature;

	public SshHostKeyCapabilities RequiredHostKeyCapabilities => SshHostKeyCapabilities.Signature;

	public int SecurityStrength => 256;

	public IReadOnlyList<SshMessageDeclaration> Messages { get; } = [new(30, SentByServer: false, MaximumCount: 1)];

	public ValueTask<SshKeyExchangeResult> RunClientAsync(ISshClientKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();

	public ValueTask<SshKeyExchangeResult> RunServerAsync(ISshServerKeyExchangeContext context, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}

/// <summary>A public key algorithm that takes every signature.</summary>
internal sealed class TakingEverySignature(string name) : ISshPublicKeyAlgorithm
{
	public string Name => name;

	public string KeyType => name;

	public SshHostKeyCapabilities Capabilities => SshHostKeyCapabilities.Signature;

	public bool Verify(SshPublicKey publicKey, ReadOnlySpan<byte> data, ReadOnlySpan<byte> signature) => true;
}

/// <summary>A key type that takes every blob.</summary>
internal sealed class TakingEveryKey(string name) : ISshKeyType
{
	public string Name => name;

	public bool IsValidPublicKey(ReadOnlySpan<byte> blob) => true;

	public ReadOnlyMemory<byte> GetFingerprintInput(SshPublicKey publicKey) => publicKey.Blob;

	public ISshPrivateKey? ImportPkcs8PrivateKey(ReadOnlySpan<byte> privateKeyInfo) => null;

	public ISshPrivateKey ImportAgentPrivateKey(ReadOnlySpan<byte> data, out int bytesRead) => throw new NotSupportedException();
}

/// <summary>A cipher under a name of the caller, which would protect nothing.</summary>
internal sealed class NamedCipher(string name) : ISshCipherAlgorithm
{
	public string Name => name;

	public int KeyLength => 32;

	public int IvLength => 12;

	public int BlockSize => 16;

	public SshCipherMacMode MacMode => SshCipherMacMode.IntegratedSameName;

	public int TagLength => 16;

	public SshPacketLengthEncoding LengthEncoding => SshPacketLengthEncoding.Clear;

	public bool AlignsLengthField => false;

	public bool ExposesNextIv => false;

	public bool RequiresStrictKeyExchange => false;

	public ISshPacketEncryptor CreateEncryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new NotSupportedException();

	public ISshPacketDecryptor CreateDecryptor(ReadOnlySpan<byte> key, ReadOnlySpan<byte> iv) => throw new NotSupportedException();
}

/// <summary>A MAC that nobody would want.</summary>
internal sealed class NamedMac(string name) : ISshMacAlgorithm
{
	public string Name => name;

	public int KeyLength => 32;

	public int TagLength => 32;

	public bool EncryptThenMac => true;

	public ISshMac Create(ReadOnlySpan<byte> key) => throw new NotSupportedException();
}

/// <summary>A compression method under a name of the caller.</summary>
internal sealed class NamedCompression(string name) : ISshCompressionAlgorithm
{
	public string Name => name;

	public bool StartsAfterAuthentication => false;

	public ISshCompressor CreateCompressor() => throw new NotSupportedException();

	public ISshDecompressor CreateDecompressor() => throw new NotSupportedException();
}

/// <summary>A restriction of an application that allows everything.</summary>
internal sealed class AllowingAll : ISshRestriction
{
	public string Name => "anything";
}

/// <summary>A preference that lets the order of the server decide whatever the two sides list.</summary>
internal sealed class ServerAlwaysDecides : ISshExtension, ISshAlgorithmPreference
{
	public string Name => "server-decides@example.com";

	public ReadOnlyMemory<byte>? GetValue(SshExtensionContext context) => null;

	public string? GetIndicator(bool isServer) => null;

	public bool ServerOrderApplies(IReadOnlyList<string> clientNames, IReadOnlyList<string> serverNames) => true;
}

/// <summary>A policy that asks for one of the methods and admits "none" too.</summary>
internal sealed class AnyOf(params string[] methods) : ISshAuthenticationPolicy
{
	public ValueTask<SshAuthenticationRequirement> GetRequirementAsync(
		string userName,
		System.Net.EndPoint? remoteEndPoint,
		CancellationToken cancellationToken = default) => ValueTask.FromResult(new SshAuthenticationRequirement
		{
			AllowsNone = true,
			Sequences = [.. methods.Select(static method => (IReadOnlyList<string>)[method])],
		});
}

/// <summary>A server method that logs in whoever asks.</summary>
internal sealed class TakingEveryone(string name, ConcurrentQueue<string> asked) : ISshServerAuthenticationMethod
{
	public string Name => name;

	public SshTransportProtections RequiredProtection => SshTransportProtections.None;

	public IReadOnlyList<SshMessageDeclaration> Messages => [];

	public ValueTask<SshServerAuthenticationResult> AuthenticateAsync(ISshServerAuthenticationContext context, CancellationToken cancellationToken = default)
	{
		asked.Enqueue(name);

		return ValueTask.FromResult(new SshServerAuthenticationResult { Decision = SshServerAuthenticationDecision.Accepted });
	}
}

/// <summary>A public key verifier that accepts every key and counts the questions.</summary>
internal sealed class TakingEveryUserKey(ConcurrentQueue<string> asked) : ISshPublicKeyVerifier
{
	public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
	{
		asked.Enqueue("publickey");

		return ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true });
	}
}
