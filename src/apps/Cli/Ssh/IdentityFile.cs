// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>Reads a private key file, asking for its passphrase where it has one.</summary>
internal static class IdentityFile
{
	/// <summary>Reads a key.</summary>
	/// <param name="path">The file.</param>
	/// <param name="registry">The key types.</param>
	/// <param name="terminal">Where the passphrase comes from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the key, which the caller disposes.</returns>
	public static async Task<ISshPrivateKey> ReadAsync(string path, ISshRegistry registry, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		(ISshPrivateKey key, char[] passphrase) = await ReadWithPassphraseAsync(path, registry, terminal, cancellationToken).ConfigureAwait(false);
		Array.Clear(passphrase);

		return key;
	}

	/// <summary>Reads a key and keeps the passphrase that opened it, for whoever reads the file again.</summary>
	/// <param name="path">The file.</param>
	/// <param name="registry">The key types.</param>
	/// <param name="terminal">Where the passphrase comes from.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="Task{TResult}"/> that returns the key, which the caller disposes, and the passphrase, which the caller
	/// erases; it is empty where the file has none.
	/// </returns>
	public static async Task<(ISshPrivateKey Key, char[] Passphrase)> ReadWithPassphraseAsync(
		string path,
		ISshRegistry registry,
		ICliTerminal terminal,
		CancellationToken cancellationToken)
	{
		string text;
		FileStream file = File.OpenRead(path);

		await using (file.ConfigureAwait(false))
		{
			LocalFiles.RefuseOpenToOthers(file);
			using StreamReader reader = new(file);
			text = await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
		}

		char[] passphrase = text.Contains("ENCRYPTED", StringComparison.Ordinal)
			? await terminal.ReadSecretAsync("Passphrase of the key: ", cancellationToken).ConfigureAwait(false) ?? []
			: [];

		try
		{
			return (SshPrivateKeyFile.Parse(text, registry, passphrase), passphrase);
		}
		catch
		{
			Array.Clear(passphrase);

			throw;
		}
	}
}
