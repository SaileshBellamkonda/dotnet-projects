// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.Workflow.Steps.Ftp;

/// <summary>
/// An FTP server on the loopback interface that does what a hostile or a poor server would, so that the real client is tested against it.
/// </summary>
internal sealed class FakeFtpsServer : IAsyncDisposable
{
	private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
	private readonly CancellationTokenSource _stop = new();
	private readonly Task _sessions;

	public FakeFtpsServer()
	{
		_listener.Start();
		_sessions = AcceptAsync();
	}

	public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

	/// <summary>Gets the certificate of the control connection; no client trusts it.</summary>
	public X509Certificate2 Certificate { get; } = SelfSigned();

	/// <summary>Gets or sets the certificate of the data connections; <see langword="null"/> for the one of the control connection.</summary>
	public X509Certificate2? DataCertificate { get; set; }

	public bool ImplicitTls { get; set; }

	public bool RefusesTls { get; set; }

	public bool RefusesProtection { get; set; }

	public bool EndlessGreeting { get; set; }

	public bool KnowsMlst { get; set; } = true;

	/// <summary>Gets or sets the address that the answer to PASV names.</summary>
	public string PassiveAddress { get; set; } = "127,0,0,1";

	/// <summary>Gets or sets how many bytes a download sends, to fall short of the size it states.</summary>
	public int? BytesSent { get; set; }

	public string TransferReply { get; set; } = "226 Transfer complete";

	public bool KnowsSize { get; set; } = true;

	/// <summary>Gets or sets the answer to SIZE for a file that is there; <see langword="null"/> for its true size.</summary>
	public string? SizeReply { get; set; }

	public ConcurrentDictionary<string, byte[]> Files { get; } = new(StringComparer.Ordinal);

	/// <summary>Gets the commands of the clients, each with whether it came over TLS.</summary>
	public ConcurrentQueue<(string Command, bool Encrypted)> Commands { get; } = new();

	public IEnumerable<string> Verbs => Commands.Select(static entry => entry.Command.Split(' ')[0]);

	/// <summary>Gets how many bytes clients have sent over data connections.</summary>
	/// <remarks>
	/// The server side of a TLS handshake can end before the client has judged the certificate, so only what arrives shows what was sent.
	/// </remarks>
	public long BytesReceived { get; private set; }

	/// <summary>Gets the TLS version of the last protected data connection.</summary>
	public SslProtocols? DataProtocol { get; private set; }

	public string Thumbprint => Certificate.GetCertHashString(HashAlgorithmName.SHA256);

	public static X509Certificate2 SelfSigned()
	{
		using ECDsa key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
		CertificateRequest request = new("CN=localhost", key, HashAlgorithmName.SHA256);
		using X509Certificate2 created = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

		// Windows takes no key that lives in memory only for the server side of TLS
		return X509CertificateLoader.LoadPkcs12(created.Export(X509ContentType.Pkcs12), password: null);
	}

	public async ValueTask DisposeAsync()
	{
		await _stop.CancelAsync().ConfigureAwait(false);
		_listener.Stop();
		await _sessions.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_listener.Dispose();
		_stop.Dispose();
		Certificate.Dispose();
		DataCertificate?.Dispose();
	}

	private async Task AcceptAsync()
	{
		while (!_stop.IsCancellationRequested)
		{
			using TcpClient client = await _listener.AcceptTcpClientAsync(_stop.Token).ConfigureAwait(false);
			try
			{
				await ServeAsync(client.GetStream()).ConfigureAwait(false);
			}
			catch (Exception exception) when (exception is IOException or SocketException or AuthenticationException)
			{
				// The client went away, which is what most of these tests expect
			}
		}
	}

	private async Task<Stream> SecureAsync(Stream plain, X509Certificate2 certificate)
	{
		SslStream secured = new(plain, leaveInnerStreamOpen: false);
		await secured.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate }, _stop.Token).ConfigureAwait(false);
		return secured;
	}

	private async Task ReplyAsync(Stream control, string reply)
		=> await control.WriteAsync(Encoding.ASCII.GetBytes(reply + "\r\n"), _stop.Token).ConfigureAwait(false);

	// Read byte by byte, so that nothing of a TLS handshake that follows a command is taken
	private async Task<string?> ReadLineAsync(Stream control)
	{
		List<byte> line = [];
		byte[] next = new byte[1];
		while (await control.ReadAsync(next, _stop.Token).ConfigureAwait(false) == 1)
		{
			if (next[0] == '\n')
			{
				return Encoding.UTF8.GetString([.. line]).TrimEnd('\r');
			}

			line.Add(next[0]);
		}

		return null;
	}

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Closing the client ends the TLS stream; the listeners are stopped.")]
	private async Task ServeAsync(Stream control)
	{
		bool encrypted = ImplicitTls;
		bool protectedData = false;
		TcpListener? passive = null;
		if (ImplicitTls)
		{
			control = await SecureAsync(control, Certificate).ConfigureAwait(false);
		}

		if (EndlessGreeting)
		{
			byte[] filler = Encoding.ASCII.GetBytes("220 " + new string('a', 64 * 1024));
			for (int sent = 0; sent < 100; sent++)
			{
				await control.WriteAsync(filler, _stop.Token).ConfigureAwait(false);
			}

			return;
		}

		await ReplyAsync(control, "220 ready").ConfigureAwait(false);
		while (await ReadLineAsync(control).ConfigureAwait(false) is { } command)
		{
			Commands.Enqueue((command, encrypted));
			string argument = command.Contains(' ', StringComparison.Ordinal) ? command[(command.IndexOf(' ', StringComparison.Ordinal) + 1)..] : string.Empty;
			switch (command.Split(' ')[0])
			{
				case "AUTH" when !RefusesTls:
					await ReplyAsync(control, "234 go on").ConfigureAwait(false);
					control = await SecureAsync(control, Certificate).ConfigureAwait(false);
					encrypted = true;
					break;
				case "USER":
					await ReplyAsync(control, "331 password").ConfigureAwait(false);
					break;
				case "PASS":
					await ReplyAsync(control, "230 signed in").ConfigureAwait(false);
					break;
				case "PBSZ" or "TYPE" or "OPTS":
					await ReplyAsync(control, "200 done").ConfigureAwait(false);
					break;
				case "PROT" when !RefusesProtection:
					protectedData = argument == "P";
					await ReplyAsync(control, "200 done").ConfigureAwait(false);
					break;
				case "FEAT":
					await ReplyAsync(control, "211-Features\r\n" + (KnowsMlst ? " MLST type*;size*;modify*;\r\n" : string.Empty) + (KnowsSize ? " SIZE\r\n" : string.Empty) + "211 End")
						.ConfigureAwait(false);
					break;
				case "PWD":
					await ReplyAsync(control, "257 \"/\"").ConfigureAwait(false);
					break;
				case "MLST" when Files.TryGetValue(argument, out byte[]? found):
					await ReplyAsync(control, $"250-Listing\r\n type=file;size={found.Length};modify=20260304050607; {argument}\r\n250 End").ConfigureAwait(false);
					break;
				case "SIZE" when Files.TryGetValue(argument, out byte[]? sized):
					await ReplyAsync(control, SizeReply ?? $"213 {sized.Length}").ConfigureAwait(false);
					break;
				case "MLST" or "SIZE" or "CWD":
					await ReplyAsync(control, "550 no such file").ConfigureAwait(false);
					break;
				case "PASV":
					passive?.Stop();
					passive = new TcpListener(IPAddress.Loopback, 0);
					passive.Start();
					int port = ((IPEndPoint)passive.LocalEndpoint).Port;
					await ReplyAsync(control, $"227 Entering Passive Mode ({PassiveAddress},{port / 256},{port % 256})").ConfigureAwait(false);
					break;
				case "RETR" or "STOR" when passive is not null:
					await TransferAsync(control, passive, command.StartsWith("RETR", StringComparison.Ordinal), argument, protectedData).ConfigureAwait(false);
					break;
				case "QUIT":
					await ReplyAsync(control, "221 bye").ConfigureAwait(false);
					passive?.Stop();
					return;
				default:
					await ReplyAsync(control, "502 no").ConfigureAwait(false);
					break;
			}
		}

		passive?.Stop();
	}

	private async Task TransferAsync(Stream control, TcpListener passive, bool download, string path, bool protectedData)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
		limit.CancelAfter(TimeSpan.FromSeconds(10));
		using TcpClient data = await passive.AcceptTcpClientAsync(limit.Token).ConfigureAwait(false);
		await ReplyAsync(control, "150 opening").ConfigureAwait(false);
		Stream stream = protectedData
			? await SecureAsync(data.GetStream(), DataCertificate ?? Certificate).ConfigureAwait(false)
			: data.GetStream();
		DataProtocol = (stream as SslStream)?.SslProtocol;
		await using (stream.ConfigureAwait(false))
		{
			if (download)
			{
				byte[] content = Files[path];
				await stream.WriteAsync(content.AsMemory(0, BytesSent ?? content.Length), limit.Token).ConfigureAwait(false);
			}
			else
			{
				using MemoryStream received = new();
				await stream.CopyToAsync(received, limit.Token).ConfigureAwait(false);
				Files[path] = received.ToArray();
				BytesReceived += received.Length;
			}
		}

		await ReplyAsync(control, TransferReply).ConfigureAwait(false);
	}
}
