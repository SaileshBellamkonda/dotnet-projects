// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Recording;

/// <summary>
/// Keeps the parts of recordings as files of one directory.
/// </summary>
/// <remarks>
/// <para>
/// Files are created with access for the account of the process alone: mode 600 on Unix, and on Windows an access list
/// with that account only. A name that is not a plain file name in the directory is refused.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
public sealed class SshRecordingDirectory : ISshRecordingStorage
{
	/// <summary>Initializes a new instance of the <see cref="SshRecordingDirectory"/> class.</summary>
	/// <param name="path">The directory, which is created when it is missing.</param>
	/// <exception cref="ArgumentException">Thrown when <paramref name="path"/> is empty.</exception>
	public SshRecordingDirectory(string path) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask VerifyAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<Stream> CreatePartAsync(string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public IAsyncEnumerable<string> ListPartsAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask<Stream> OpenPartAsync(string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DeletePartAsync(string name, CancellationToken cancellationToken = default) => throw new NotImplementedException();
}
