// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;

namespace GoldBull.NetTiller.Protocol.NetConf.Loopback;

/// <summary>
/// The <c>s_server</c> command of OpenSSL, which refuses a client certificate of an authority that it does not know with a TLS alert. A server of .NET closes such a connection without an alert, so it cannot stand in.
/// </summary>
internal sealed class OpenSslRefusingServer : IDisposable
{
	private readonly DirectoryInfo _folder;

	private readonly Process _process;

	private OpenSslRefusingServer(DirectoryInfo folder, Process process, int port)
	{
		_folder = folder;
		_process = process;
		Port = port;
	}

	internal int Port { get; }

	/// <summary>Starts the server, or returns <see langword="null"/> where no OpenSSL command is installed.</summary>
	/// <param name="server">The certificate of the server with its key, which are written to a temporary folder for the life of the process.</param>
	/// <param name="clientAuthority">The only authority whose client certificates the server accepts.</param>
	/// <param name="version">The version switch, <c>-tls1_2</c> or <c>-tls1_3</c>.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A task that returns the listening server.</returns>
	internal static async Task<OpenSslRefusingServer?> StartAsync(X509Certificate2 server, X509Certificate2 clientAuthority, string version, CancellationToken cancellationToken = default)
	{
		int port;
		using (TcpListener free = new(IPAddress.Loopback, 0))
		{
			free.Start();
			port = ((IPEndPoint)free.LocalEndpoint).Port;
		}

		DirectoryInfo folder = Directory.CreateTempSubdirectory("netconf-tls-");
		string certificate = Path.Combine(folder.FullName, "server.pem");
		string key = Path.Combine(folder.FullName, "server.key");
		string authority = Path.Combine(folder.FullName, "authority.pem");
		await File.WriteAllTextAsync(certificate, server.ExportCertificatePem(), cancellationToken).ConfigureAwait(false);
		await File.WriteAllTextAsync(key, NetConfTestCertificates.KeyPem(server), cancellationToken).ConfigureAwait(false);
		await File.WriteAllTextAsync(authority, clientAuthority.ExportCertificatePem(), cancellationToken).ConfigureAwait(false);

		ProcessStartInfo start = new("openssl") { RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
		// -rev: the server never reads its input, which stalls the handshake on Windows when it is redirected.
		foreach (string argument in (string[])["s_server", "-rev", "-accept", $"127.0.0.1:{port}", "-naccept", "1", "-Verify", "1", "-verify_return_error", "-CAfile", authority, "-cert", certificate, "-key", key, version])
		{
			start.ArgumentList.Add(argument);
		}

		Process process;
		try
		{
			process = Process.Start(start)!;
		}
		catch (System.ComponentModel.Win32Exception)
		{
			folder.Delete(recursive: true);
			return null;
		}

		OpenSslRefusingServer started = new(folder, process, port);
		string? line;
		do
		{
			line = await process.StandardOutput.ReadLineAsync(cancellationToken).ConfigureAwait(false);
		}
		while (line is not null && !line.StartsWith("ACCEPT", StringComparison.Ordinal));

		_ = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
		_ = process.StandardError.ReadToEndAsync(CancellationToken.None);
		return started;
	}

	public void Dispose()
	{
		if (!_process.HasExited)
		{
			_process.Kill();
		}

		_ = _process.WaitForExit(TimeSpan.FromSeconds(10));
		_process.Dispose();
		_folder.Delete(recursive: true);
	}
}
