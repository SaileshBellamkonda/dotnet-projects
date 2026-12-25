// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Certificates.Types.Doubles;

/// <summary>Known hosts that answer every host with the same entries.</summary>
internal sealed class KnownHosts(params (SshKnownHostKind Kind, SshPublicKey Key)[] entries) : ISshKnownHostStore
{
	private readonly (SshKnownHostKind Kind, SshPublicKey Key)[] _entries = entries;

	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult<IReadOnlyList<SshKnownHost>>(
			[.. _entries.Select(entry => new SshKnownHost { HostName = hostName, Port = port, Kind = entry.Kind, Key = entry.Key })]);

	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotSupportedException();

	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
		throw new NotSupportedException();
}
