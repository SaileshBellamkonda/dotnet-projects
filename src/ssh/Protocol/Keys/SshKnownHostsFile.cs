// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The known hosts store in a file of our own format.</summary>
/// <remarks>
/// <para>
/// The format is described in <c>docs/dev/ssh/key-formats.md</c>. The file is read on every call, so changes by other
/// processes are seen. A file that cannot be read completely fails the call and is not rewritten.
/// </para>
/// <para>
/// Specification: RFC 4251 section 4.1.
/// </para>
/// </remarks>
public sealed class SshKnownHostsFile : ISshKnownHostStore
{
	/// <summary>Initializes a new instance of the <see cref="SshKnownHostsFile"/> class.</summary>
	/// <param name="path">The path of the file, which is created on the first change.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty.</exception>
	public SshKnownHostsFile(string path) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<IReadOnlyList<SshKnownHost>> FindAsync(string hostName, int port, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask AddAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<bool> RemoveAsync(SshKnownHost entry, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<bool> ReplaceAsync(SshKnownHost current, SshKnownHost replacement, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
