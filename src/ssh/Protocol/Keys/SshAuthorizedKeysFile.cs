// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Protocol.Keys;

/// <summary>The authorized keys store in a file of our own format.</summary>
/// <remarks>
/// <para>
/// The format is described in <c>docs/dev/ssh/key-formats.md</c>. The file is read on every call, so changes by other
/// processes are seen. A file that cannot be read completely fails the call and is not rewritten.
/// </para>
/// <para>
/// Specification: RFC 4819 section 4.1.
/// </para>
/// </remarks>
public sealed class SshAuthorizedKeysFile : ISshAuthorizedKeyStore
{
	/// <summary>Initializes a new instance of the <see cref="SshAuthorizedKeysFile"/> class.</summary>
	/// <param name="path">The path of the file, which is created on the first change.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty.</exception>
	public SshAuthorizedKeysFile(string path) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<IReadOnlyList<SshAuthorizedKey>> FindAsync(string userName, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask AddAsync(string userName, SshAuthorizedKey key, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc />
	public ValueTask<bool> RemoveAsync(string userName, SshPublicKey publicKey, CancellationToken cancellationToken = default) =>
		throw new NotImplementedException();
}
