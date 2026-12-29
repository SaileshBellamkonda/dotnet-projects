// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Apps.Cli.Ssh;

/// <summary>
/// The console of the process.
/// </summary>
internal sealed class ConsoleTerminal : ICliTerminal
{
	/// <inheritdoc />
	public bool IsInteractive => !Console.IsInputRedirected;

	/// <inheritdoc />
	public TextWriter Out => Console.Out;

	/// <inheritdoc />
	public TextWriter Error => Console.Error;

	/// <inheritdoc />
	public async ValueTask<char[]?> ReadSecretAsync(string prompt, CancellationToken cancellationToken = default)
	{
		if (!IsInteractive)
		{
			// A read of the console cannot be canceled, so only the wait for it is.
			return await Task.Run(() => ReadLine(Console.In), cancellationToken).WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		await Console.Error.WriteAsync(prompt).ConfigureAwait(false);

		try
		{
			return await ReadKeysAsync(cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			await Console.Error.WriteLineAsync().ConfigureAwait(false);
		}
	}

	// One line, without ever making a string of it; null at the end of the input.
	private static char[]? ReadLine(TextReader reader)
	{
		SecretBuffer secret = new();
		int next = reader.Read();

		if (next < 0)
		{
			return null;
		}

		for (; next >= 0 && next != '\n'; next = reader.Read())
		{
			secret.Add((char)next);
		}

		if (secret.Last == '\r')
		{
			secret.RemoveLast();
		}

		return secret.Take();
	}

	// Keys are asked for one at a time and not shown, so that the wait can be canceled.
	private static async Task<char[]> ReadKeysAsync(CancellationToken cancellationToken)
	{
		SecretBuffer secret = new();

		while (true)
		{
			while (!Console.KeyAvailable)
			{
				await Task.Delay(20, cancellationToken).ConfigureAwait(false);
			}

			ConsoleKeyInfo key = Console.ReadKey(intercept: true);

			if (key.Key == ConsoleKey.Enter)
			{
				return secret.Take();
			}

			if (key.Key == ConsoleKey.Backspace)
			{
				secret.RemoveLast();
			}
			else if (!char.IsControl(key.KeyChar))
			{
				secret.Add(key.KeyChar);
			}
		}
	}

	// Characters that are cleared wherever they were once held.
	private sealed class SecretBuffer
	{
		private char[] _characters = new char[64];
		private int _length;

		public char Last => _length == 0 ? '\0' : _characters[_length - 1];

		public void Add(char character)
		{
			if (_length == _characters.Length)
			{
				char[] larger = new char[_length * 2];
				_characters.CopyTo(larger, 0);
				Array.Clear(_characters);
				_characters = larger;
			}

			_characters[_length++] = character;
		}

		public void RemoveLast()
		{
			if (_length > 0)
			{
				_characters[--_length] = '\0';
			}
		}

		public char[] Take()
		{
			char[] taken = _characters[.._length];
			Array.Clear(_characters);
			_length = 0;

			return taken;
		}
	}
}
