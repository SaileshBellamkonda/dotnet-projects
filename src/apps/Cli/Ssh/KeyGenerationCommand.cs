// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Globalization;

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>The <c>keygen</c> command: writes a new key pair.</summary>
internal static class KeyGenerationCommand
{
	private const string PUBLIC_SUFFIX = ".pub";

	/// <summary>Runs the command.</summary>
	/// <param name="commandLine">The command line.</param>
	/// <param name="terminal">Where the passphrase comes from and the output goes.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the exit code.</returns>
	public static async Task<int> RunAsync(CommandLine commandLine, ICliTerminal terminal, CancellationToken cancellationToken)
	{
		if (!TryChooseType(commandLine.Value("--type"), commandLine.Value("--bits"), out ISshKeyGenerator? generator, out int? bits))
		{
			return SshApplication.Usage(terminal, "The key type or size is not one that can be made.");
		}

		string privatePath = Path.GetFullPath(commandLine.Value("--out")!);
		string publicPath = privatePath + PUBLIC_SUFFIX;
		bool overwrite = commandLine.Has("--overwrite");

		// Before a passphrase is asked for; the move below refuses a file that appears in between.
		if (!overwrite && (File.Exists(privatePath) || File.Exists(publicPath)))
		{
			await terminal.Error.WriteLineAsync("error: a key file is there already; give --overwrite to replace it.").ConfigureAwait(false);

			return ExitCodes.OPERATION_FAILED;
		}

		bool unencrypted = commandLine.Has("--unencrypted");
		char[] passphrase = [];

		try
		{
			if (!unencrypted)
			{
				passphrase = await terminal.ReadSecretAsync("Passphrase: ", cancellationToken).ConfigureAwait(false) ?? [];

				if (passphrase.Length == 0)
				{
					return SshApplication.Usage(terminal, "An empty passphrase needs --unencrypted.");
				}

				if (terminal.IsInteractive && !await IsRepeatedAsync(terminal, passphrase, cancellationToken).ConfigureAwait(false))
				{
					return SshApplication.Usage(terminal, "The passphrases differ.");
				}
			}
			else
			{
				await terminal.Error.WriteLineAsync("warning: the private key is written without encryption.").ConfigureAwait(false);
			}

			using ISshPrivateKey key = generator.Generate(bits);
			SshPrivateKeyWriteOptions options = new() { Passphrase = passphrase, Unencrypted = unencrypted };

			await WriteAsync(privatePath, publicPath, key, options, overwrite, cancellationToken).ConfigureAwait(false);
			await terminal.Out.WriteLineAsync(SshFingerprint.Sha256(key.PublicKey.Blob.Span)).ConfigureAwait(false);

			return ExitCodes.SUCCESS;
		}
		finally
		{
			Array.Clear(passphrase);
		}
	}

	private static bool TryChooseType(string? type, string? size, [NotNullWhen(true)] out ISshKeyGenerator? generator, out int? bits)
	{
		generator = null;
		bits = null;
		int? asked = null;

		if (size is not null)
		{
			if (!int.TryParse(size, NumberStyles.None, CultureInfo.InvariantCulture, out int number))
			{
				return false;
			}

			asked = number;
		}

		switch (type ?? "ecdsa")
		{
			case "ecdsa":
				generator = asked switch
				{
					null or 256 => SshEcdsaKeyType.NistP256,
					384 => SshEcdsaKeyType.NistP384,
					521 => SshEcdsaKeyType.NistP521,
					_ => null,
				};

				return generator is not null;

			case "rsa" when asked is null or (>= 2048 and <= 16384) && (asked ?? 0) % 8 == 0:
				generator = new SshRsaKeyType();
				bits = asked;

				return true;

			default:
				return false;
		}
	}

	private static async Task<bool> IsRepeatedAsync(ICliTerminal terminal, char[] passphrase, CancellationToken cancellationToken)
	{
		char[] again = await terminal.ReadSecretAsync("Repeat the passphrase: ", cancellationToken).ConfigureAwait(false) ?? [];
		bool same = again.AsSpan().SequenceEqual(passphrase);
		Array.Clear(again);

		return same;
	}

	// Both files are complete under other names before either takes its place. The library creates the private one for its
	// owner only, and a move keeps that.
	private static async Task WriteAsync(
		string privatePath,
		string publicPath,
		ISshPrivateKey key,
		SshPrivateKeyWriteOptions options,
		bool overwrite,
		CancellationToken cancellationToken)
	{
		string suffix = $".{Path.GetRandomFileName()}.tmp";

		try
		{
			await SshPrivateKeyFile.WriteFileAsync(privatePath + suffix, key, options, cancellationToken).ConfigureAwait(false);
			await File.WriteAllTextAsync(publicPath + suffix, new SshPublicKeyFile { Key = key.PublicKey }.Write(), cancellationToken).ConfigureAwait(false);
			File.Move(privatePath + suffix, privatePath, overwrite);
			File.Move(publicPath + suffix, publicPath, overwrite);
		}
		finally
		{
			// Gone after a successful move; File.Delete takes a missing file.
			File.Delete(privatePath + suffix);
			File.Delete(publicPath + suffix);
		}
	}
}
