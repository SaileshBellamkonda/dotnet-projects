// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Sftp.Server.Tests.Doubles;

/// <summary>
/// What a test changes about the server.
/// </summary>
internal sealed record SftpHostSettings
{
	/// <summary>Gets whether the SFTP options are left as they are by default.</summary>
	public bool DefaultOptions { get; init; }

	public Action<SshSftpServerOptions>? Options { get; init; }

	public Action<ISshChannelsBuilder>? Channels { get; init; }

	public Action<ISshServerBuilder>? Server { get; init; }

	/// <summary>Gets the file system; <see langword="null"/> uses the local one on <see cref="SftpHost.Root"/>.</summary>
	public ISshSftpFileSystemProvider? Files { get; init; }

	/// <summary>Gets the path policy; <see langword="null"/> allows every path.</summary>
	public ISshPathPolicy? Policy { get; init; }

	/// <summary>Gets whether no path policy is registered at all.</summary>
	public bool WithoutPathPolicy { get; init; }

	/// <summary>Gets the path policy of a second server; with one, the host has the two named servers.</summary>
	public ISshPathPolicy? SecondPolicy { get; init; }

	public TimeProvider? TimeProvider { get; init; }

	/// <summary>Gets what the server logs to; <see langword="null"/> is nothing.</summary>
	public ILoggerFactory? Log { get; init; }
}

/// <summary>
/// The server library with SFTP on an in-memory listener and a temporary folder as the root of its files.
/// </summary>
internal sealed class SftpHost : IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string USER = "tester";
	public const string PASSWORD = "correct-horse";

	private readonly InMemoryListener _listener = new();
	private readonly InMemoryListener _second = new();
	private readonly List<SftpClient> _clients = [];
	private readonly DirectoryInfo _base = Directory.CreateTempSubdirectory("sftp-");
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ServiceProvider _provider;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private SftpHost(SftpHostSettings settings)
	{
		Root = _base.CreateSubdirectory("root").FullName;
		Outside = _base.CreateSubdirectory("outside").FullName;
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection services = new();

		if (settings.TimeProvider is not null)
		{
			services.AddSingleton(settings.TimeProvider);
		}

		if (settings.Log is not null)
		{
			services.AddSingleton(settings.Log);
		}

		ISshPathPolicy? policy = settings.WithoutPathPolicy ? null : settings.Policy ?? new AllowPaths();

		if (settings.SecondPolicy is null)
		{
			Configure(services.AddSshServer(), _listener, policy, settings);
		}
		else
		{
			Configure(services.AddSshServer("first"), _listener, policy, settings);
			Configure(services.AddSshServer("second"), _second, settings.SecondPolicy, settings);
		}

		_provider = services.BuildServiceProvider();
	}

	private void Configure(ISshServerBuilder builder, InMemoryListener listener, ISshPathPolicy? policy, SftpHostSettings settings)
	{
		builder.UseListener(OWNER, listener);
		builder.UsePasswordVerifier(OWNER, new AnyUserPassword());
		builder.AddAuthorizationPolicy(OWNER, "test", new AllowLogin());

		if (policy is not null)
		{
			builder.AddPathPolicy(OWNER, "test", policy);
		}

		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.ConfigureChannels(channels =>
		{
			channels.AddSftpServer(OWNER, settings.DefaultOptions ? null : options =>
			{
				options.Enabled = true;
				settings.Options?.Invoke(options);
			});

			if (settings.Files is null)
			{
				channels.UseSftpLocalFileSystem(OWNER, Root);
			}
			else
			{
				channels.UseSftpFileSystem(OWNER, settings.Files);
			}

			settings.Channels?.Invoke(channels);
		});
		settings.Server?.Invoke(builder);
	}

	/// <summary>Gets the folder the built-in file system is confined to.</summary>
	public string Root { get; }

	/// <summary>Gets a folder beside the root that no client may reach.</summary>
	public string Outside { get; }

	/// <summary>Gets the path of a name below the root on disk.</summary>
	public string Local(string name) => Path.Combine(Root, name);

	public static async Task<SftpHost> StartAsync(CancellationToken cancellationToken, SftpHostSettings? settings = null)
	{
		SftpHost host = new(settings ?? new SftpHostSettings());
		await host.StartServicesAsync(cancellationToken);

		return host;
	}

	/// <summary>Validates the configuration and starts what the server registered, as a generic host does.</summary>
	public async Task StartServicesAsync(CancellationToken cancellationToken)
	{
		_provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	/// <summary>Logs a client in; it has no channel yet.</summary>
	public Task<SftpClient> LogInAsync(CancellationToken cancellationToken, string user = USER) => LogInAsync(_listener, user, cancellationToken);

	/// <summary>Logs a client in and starts the subsystem with a version.</summary>
	public Task<SftpClient> OpenAsync(CancellationToken cancellationToken, uint version = 3) => OpenAsync(_listener, version, cancellationToken);

	/// <summary>Does the same on the second server.</summary>
	public Task<SftpClient> OpenSecondAsync(CancellationToken cancellationToken) => OpenAsync(_second, 3, cancellationToken);

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host disposes its clients.")]
	private async Task<SftpClient> LogInAsync(InMemoryListener listener, string user, CancellationToken cancellationToken)
	{
		InMemoryCarrier client = listener.Connect();

		SftpClient sftp = await SftpClient.LogInAsync(client, user, cancellationToken);
		_clients.Add(sftp);

		return sftp;
	}

	private async Task<SftpClient> OpenAsync(InMemoryListener listener, uint version, CancellationToken cancellationToken)
	{
		SftpClient client = await LogInAsync(listener, USER, cancellationToken);

		Assert.True(await client.RequestSubsystemAsync(cancellationToken));
		await client.InitializeAsync(version, cancellationToken);

		return client;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (SftpClient client in _clients)
		{
			await client.DisposeAsync();
		}

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true));
		}

		await _provider.DisposeAsync();
		await _listener.DisposeAsync();
		await _second.DisposeAsync();
		_hostKey.Dispose();

		foreach (FileInfo file in _base.EnumerateFiles("*", SearchOption.AllDirectories))
		{
			file.Attributes = FileAttributes.Normal;
		}

		_base.Delete(recursive: true);
	}

	private sealed class InMemoryListener : ISshServerListenerFactory, ISshServerListener
	{
		private readonly Channel<InMemoryCarrier> _incoming = System.Threading.Channels.Channel.CreateUnbounded<InMemoryCarrier>();

		public EndPoint? LocalEndPoint { get; } = new IPEndPoint(IPAddress.Loopback, 22);

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The server owns its end and the caller the other.")]
		public InMemoryCarrier Connect()
		{
			(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(serverEndPoint: LocalEndPoint);
			_incoming.Writer.TryWrite(server);

			return client;
		}

		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) => ValueTask.FromResult<ISshServerListener>(this);

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			try
			{
				return await _incoming.Reader.ReadAsync(cancellationToken);
			}
			catch (ChannelClosedException)
			{
				throw new ObjectDisposedException(nameof(InMemoryListener));
			}
		}

		public ValueTask DisposeAsync()
		{
			_incoming.Writer.TryComplete();

			return ValueTask.CompletedTask;
		}
	}

	private sealed class AnyUserPassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class AllowLogin : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}

	private sealed class AllowPaths : ISshPathPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshPathRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}
