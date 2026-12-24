// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;

namespace GoldBull.Apps.Cli.Ssh.Doubles;

/// <summary>A terminal that answers prompts from a list and keeps what was written.</summary>
[SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable", Justification = "The writers hold text in memory only.")]
internal sealed class Terminal(params string[] secrets) : ICliTerminal
{
	private readonly ConcurrentQueue<string> _secrets = new(secrets);
	private readonly SharedText _out = new();
	private readonly SharedText _error = new();

	public bool IsInteractive { get; init; }

	public TextWriter Out => _out;

	public TextWriter Error => _error;

	public ConcurrentQueue<string> Prompts { get; } = new();

	public string Output => _out.ToString();

	public string Errors => _error.ToString();

	public ValueTask<char[]?> ReadSecretAsync(string prompt, CancellationToken cancellationToken = default)
	{
		Prompts.Enqueue(prompt);

		return ValueTask.FromResult(_secrets.TryDequeue(out string? secret) ? secret.ToCharArray() : null);
	}

	/// <summary>Runs the tool with this terminal and returns the exit code.</summary>
	public Task<int> RunAsync(CancellationToken cancellationToken, params IReadOnlyList<string> arguments) =>
		SshApplication.RunAsync(arguments, this, cancellationToken);

	/// <summary>Text that a server writes while a test reads it.</summary>
	private sealed class SharedText : TextWriter
	{
		private readonly StringBuilder _text = new();

		public override Encoding Encoding => Encoding.UTF8;

		public override void Write(char value)
		{
			lock (_text)
			{
				_text.Append(value);
			}
		}

		public override string ToString()
		{
			lock (_text)
			{
				return _text.ToString();
			}
		}
	}
}

/// <summary>An empty folder that one test works in.</summary>
internal sealed class TestFolder : IDisposable
{
	private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("ssh-cli-");

	public string Root => _root.FullName;

	public string this[string name] => Path.Combine(_root.FullName, name);

	/// <summary>Gets every file below the folder.</summary>
	public IEnumerable<string> Files => Directory.EnumerateFiles(_root.FullName, "*", SearchOption.AllDirectories);

	public void Dispose() => _root.Delete(recursive: true);
}

/// <summary>Keys in the forms the tool reads and writes, made with .NET alone.</summary>
internal static class TestKeys
{
	/// <summary>Writes an unencrypted nistp256 key and returns its public key blob.</summary>
	public static byte[] Write(string path)
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		File.WriteAllText(path, key.ExportPkcs8PrivateKeyPem());

		// A private key file that others can read is refused.
		if (!OperatingSystem.IsWindows())
		{
			File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite);
		}

		return Blob(key);
	}

	public static byte[] Blob(ECDsa key)
	{
		ECPoint point = key.ExportParameters(includePrivateParameters: false).Q;

		return new PeerDataWriter()
			.WriteString("ecdsa-sha2-nistp256")
			.WriteString("nistp256")
			.WriteString([4, .. point.X!, .. point.Y!])
			.ToArray();
	}

	public static string Fingerprint(ReadOnlySpan<byte> blob) => "SHA256:" + Convert.ToBase64String(SHA256.HashData(blob)).TrimEnd('=');

	/// <summary>Reads the blob of an RFC 4716 public key file.</summary>
	public static byte[] ReadPublicKeyFile(string path)
	{
		string[] lines = File.ReadAllLines(path);
		Assert.Equal("---- BEGIN SSH2 PUBLIC KEY ----", lines[0]);
		Assert.Equal("---- END SSH2 PUBLIC KEY ----", lines[^1]);

		// A header line holds a colon, which base64 never does, and may go on over the lines that end in a backslash.
		StringBuilder body = new();
		bool continued = false;

		foreach (string line in lines[1..^1])
		{
			if (continued || line.Contains(':', StringComparison.Ordinal))
			{
				continued = line.EndsWith('\\');
				continue;
			}

			body.Append(line);
		}

		return Convert.FromBase64String(body.ToString());
	}
}
