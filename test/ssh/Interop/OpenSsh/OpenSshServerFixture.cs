// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net.Sockets;
using System.Text;

using GoldBull.Ssh.Protocol.Keys;

namespace GoldBull.Ssh.Interop.OpenSsh;

/// <summary>
/// One OpenSSH server in a container, with a host key and a user key that are made for this run.
/// </summary>
/// <remarks>
/// <para>
/// The fixture tells a skip from a failure: when no Docker engine answers (<see cref="DockerEngineProbe"/>), nothing is
/// started and every test that asks for the server skips with the reason. When an engine answers and the server cannot be
/// started or does not answer on its published port, the failure propagates and the tests of the collection fail.
/// </para>
/// <para>
/// The server is a peer for black-box tests. What it does changes nothing without a clause of a specification.
/// </para>
/// <para>
/// Specification: none (GoldBull design).
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "Test fixture consumed via xUnit's ICollectionFixture, which requires a public type.")]
public sealed class OpenSshServerFixture : IAsyncLifetime
{
	/// <summary>The user the server lets in with <see cref="UserKey"/>.</summary>
	internal const string USER_NAME = "interop";

	// OpenSSH 10.3p1 as LinuxServer.io packages it (the image files are GPL-3.0-only, OpenSSH has a BSD-style licence),
	// pinned by the digest of the index of its platforms. The image is run, never redistributed.
	private const string IMAGE = "lscr.io/linuxserver/openssh-server:10.3_p1-r1-ls237@sha256:946fa26105e0ec212fdf821b9ddc59aab65f2c2d07c02b25ff0f5001fc332ff0";

	private const ushort SERVER_PORT = 2222;

	// The image makes its host keys here when the container starts for the first time, so each run has its own.
	private const string HOST_KEY_FILE = "/config/ssh_host_keys/ssh_host_ecdsa_key.pub";

	// The first start pulls the image.
	private static readonly TimeSpan _startTimeout = TimeSpan.FromMinutes(5);

	private static readonly TimeSpan _answerTimeout = TimeSpan.FromMinutes(1);

	private readonly ISshPrivateKey _userKey = SshEcdsaKeyType.NistP256.Generate();

	private IContainer? _container;

	private SshPublicKey? _hostKey;

	private string? _skipReason;

	/// <summary>Gets the key of <see cref="USER_NAME"/>.</summary>
	public ISshPrivateKey UserKey => _userKey;

	/// <summary>Gets the container, or skips the calling test when no Docker engine answers.</summary>
	/// <returns>The running container.</returns>
	public IContainer RequireContainer()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!;
	}

	/// <summary>Gets the key the server proves itself with, or skips the calling test when no Docker engine answers.</summary>
	/// <returns>The host key, read from inside the container.</returns>
	public SshPublicKey RequireHostKey()
	{
		_ = RequireContainer();

		return _hostKey!;
	}

	/// <summary>Reads the identification line the server sends on its published port.</summary>
	/// <param name="cancellationToken">A token that cancels the read.</param>
	/// <returns>The line, without its line end.</returns>
	public Task<string> ReadIdentificationAsync(CancellationToken cancellationToken) => ReadIdentificationAsync(RequireContainer(), cancellationToken);

	/// <inheritdoc />
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync();

		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";

			return;
		}

		using CancellationTokenSource limit = new(_startTimeout);
		_container = new ContainerBuilder(IMAGE)
			.WithEnvironment("USER_NAME", USER_NAME)
			.WithEnvironment("PUBLIC_KEY", $"{_userKey.PublicKey.KeyType} {Convert.ToBase64String(_userKey.PublicKey.Blob.Span)}")
			.WithPortBinding(SERVER_PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().AddCustomWaitStrategy(new Answers(), static strategy => strategy.WithTimeout(_answerTimeout)))
			.Build();
		await _container.StartAsync(limit.Token);
		_hostKey = await ReadHostKeyAsync(_container, limit.Token);
	}

	/// <inheritdoc />
	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync();
		}

		_userKey.Dispose();
	}

	// The file holds one line: the key type, the key blob in base64, and a comment.
	private static async Task<SshPublicKey> ReadHostKeyAsync(IContainer container, CancellationToken cancellationToken)
	{
		string line = Encoding.ASCII.GetString(await container.ReadFileAsync(HOST_KEY_FILE, cancellationToken));
		string[] fields = line.Split(' ', 3, StringSplitOptions.TrimEntries);

		return new SshPublicKey { KeyType = fields[0], Blob = Convert.FromBase64String(fields[1]) };
	}

	private static async Task<string> ReadIdentificationAsync(IContainer container, CancellationToken cancellationToken)
	{
		using TcpClient client = new();
		await client.ConnectAsync(container.Hostname, container.GetMappedPublicPort(SERVER_PORT), cancellationToken);
		using StreamReader reader = new(client.GetStream(), Encoding.ASCII);

		// A server may send other lines before its identification (RFC 4253 section 4.2).
		while (await reader.ReadLineAsync(cancellationToken) is { } line)
		{
			if (line.StartsWith("SSH-", StringComparison.Ordinal))
			{
				return line;
			}
		}

		throw new IOException("The connection closed before an identification line came.");
	}

	// The port of a container can be open before the server behind it answers, and only the published port counts.
	private sealed class Answers : IWaitUntil
	{
		private static readonly TimeSpan _attempt = TimeSpan.FromSeconds(5);

		public async Task<bool> UntilAsync(IContainer container)
		{
			using CancellationTokenSource limit = new(_attempt);

			try
			{
				_ = await ReadIdentificationAsync(container, limit.Token);

				return true;
			}
			catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException)
			{
				return false;
			}
		}
	}
}
