// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Protocol.Doubles;

/// <summary>A home folder of the user <c>ada</c> with its two key files.</summary>
internal sealed class KeyHome : IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("ssh-home-");

	public string Folder => _folder.FullName;

	public string KeysPath => Path.Combine(Folder, ".goldbull-ssh", "authorized_keys.json");

	public string TextPath => Path.Combine(Folder, ".ssh", "authorized_keys");

	/// <summary>Gets the line of a key in the text file, without options.</summary>
	public static string Text(SshPublicKey key) => $"{key.KeyType} {Convert.ToBase64String(key.Blob.Span)}";

	/// <summary>Gets the line of an entry of the library's file.</summary>
	public static string Entry(SshPublicKey key, string members = "", string user = "ada") =>
		$"{{\"user\":\"{user}\",\"key\":\"{Convert.ToBase64String(key.Blob.Span)}\"{members}}}\n";

	public SshHomeAuthorizedKeysStore Store(SshKeyStoreOptions? options = null, ISshKeyFileAccess? files = null) =>
		new(user => user == "ada" ? Folder : null, options, files);

	public Task WriteKeysAsync(string content, CancellationToken cancellationToken) => WriteAsync(KeysPath, content, cancellationToken);

	public Task WriteTextAsync(string content, CancellationToken cancellationToken) => WriteAsync(TextPath, content, cancellationToken);

	public void Dispose() => _folder.Delete(recursive: true);

	private static Task WriteAsync(string path, string content, CancellationToken cancellationToken)
	{
		_ = Directory.CreateDirectory(Path.GetDirectoryName(path)!);

		return KeyFixtures.WriteStoreAsync(path, content, cancellationToken);
	}
}
