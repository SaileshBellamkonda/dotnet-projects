// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

namespace GoldBull.Ssh.PublicKeys.Doubles;

/// <summary>Keys in memory, with counts of what was read and written.</summary>
internal sealed class MemoryKeyStore : ISshAuthorizedKeyStore
{
	private readonly Lock _gate = new();
	private readonly Dictionary<string, List<SshAuthorizedKey>> _keys = [];

	public int Reads { get; private set; }

	public int Writes { get; private set; }

	/// <summary>The keys of a user, read past the counts.</summary>
	public IReadOnlyList<SshAuthorizedKey> Of(string userName)
	{
		lock (_gate)
		{
			return _keys.TryGetValue(userName, out List<SshAuthorizedKey>? keys) ? [.. keys] : [];
		}
	}

	/// <summary>Stores a key past the counts, as an administrator does.</summary>
	public void Seed(string userName, SshPublicKey key, string? owner = null, params IReadOnlyList<SshAuthorizedKeyOption> options)
	{
		lock (_gate)
		{
			Put(userName, new SshAuthorizedKey { Key = key, Owner = owner ?? userName, Options = [.. options] });
		}
	}

	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			Reads++;
		}

		return ValueTask.FromResult(Of(userName));
	}

	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			Writes++;
			Put(userName, key);
		}

		return ValueTask.CompletedTask;
	}

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			Writes++;

			return ValueTask.FromResult(_keys.TryGetValue(userName, out List<SshAuthorizedKey>? keys) && keys.RemoveAll(entry => Same(entry.Key, publicKey)) > 0);
		}
	}

	private static bool Same(SshPublicKey first, SshPublicKey second) => first.Blob.Span.SequenceEqual(second.Blob.Span);

	private void Put(string userName, SshAuthorizedKey key)
	{
		if (!_keys.TryGetValue(userName, out List<SshAuthorizedKey>? keys))
		{
			keys = [];
			_keys.Add(userName, keys);
		}

		keys.RemoveAll(entry => Same(entry.Key, key.Key));
		keys.Add(key);
	}
}

/// <summary>Certificates in memory.</summary>
internal sealed class MemoryCertificateStore : ISshPublicKeyCertificateStore
{
	private readonly Lock _gate = new();
	private readonly List<(string User, SshPublicKeyCertificate Certificate)> _certificates = [];

	public IReadOnlyList<SshPublicKeyCertificate> Of(string userName)
	{
		lock (_gate)
		{
			return [.. _certificates.Where(entry => entry.User == userName).Select(entry => entry.Certificate)];
		}
	}

	public ValueTask<IReadOnlyList<SshPublicKeyCertificate>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(Of(userName));

	public ValueTask AddAsync(string userName, SshPublicKeyCertificate certificate, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			_certificates.RemoveAll(entry => entry.User == userName && Same(entry.Certificate, certificate));
			_certificates.Add((userName, certificate));
		}

		return ValueTask.CompletedTask;
	}

	public ValueTask<bool> RemoveAsync(string userName, SshPublicKeyCertificate certificate, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			return ValueTask.FromResult(_certificates.RemoveAll(entry => entry.User == userName && Same(entry.Certificate, certificate)) > 0);
		}
	}

	public ValueTask<IReadOnlyList<string>> GetNamespacesAsync(CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			return ValueTask.FromResult<IReadOnlyList<string>>(
				[.. _certificates.Select(entry => entry.Certificate.Namespace).Where(name => name != SshPublicKeySubsystemNames.DEFAULT_NAMESPACE).Distinct()]);
		}
	}

	private static bool Same(SshPublicKeyCertificate first, SshPublicKeyCertificate second) =>
		first.Namespace == second.Namespace && first.Format == second.Format && first.Blob.Span.SequenceEqual(second.Blob.Span);
}

/// <summary>A policy with a switch for each permission; keys may be changed.</summary>
internal sealed class AccessPolicy(bool manage = true, bool create = false) : ISshPublicKeyAccessPolicy
{
	public ValueTask<bool> CanChangeKeyAsync(string userName, SshAuthorizedKey stored, CancellationToken cancellationToken = default) => ValueTask.FromResult(true);

	public ValueTask<bool> CanManageCertificatesAsync(string userName, string certificateNamespace, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(manage);

	public ValueTask<bool> CanCreateNamespaceAsync(string userName, string certificateNamespace, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(create);
}

/// <summary>Public keys made by the test.</summary>
internal static class TestKeys
{
	public const string ALGORITHM = "ecdsa-sha2-nistp256";

	public static SshPublicKey Make()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;
		byte[] blob = new PeerDataWriter().WriteString(ALGORITHM).WriteString("nistp256").WriteString([4, .. point.X!, .. point.Y!]).ToArray();

		return new SshPublicKey { KeyType = ALGORITHM, Blob = blob };
	}
}
