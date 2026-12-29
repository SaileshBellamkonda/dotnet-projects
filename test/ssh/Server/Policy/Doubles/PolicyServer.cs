// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Ssh.Server.TestKit;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Server.Policy.Doubles;

/// <summary>
/// A server on a <see cref="SourceListener"/> with one host key, a password verifier that takes
/// <see cref="PASSWORD"/> from any user, commands and shells of <see cref="RecordedCommands"/>, TCP forwarding, SFTP on a
/// folder of its own and an audit sink. It has no authorization policy but what the test adds.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Public constants of this repository are upper case.")]
internal sealed class PolicyServer : IAsyncDisposable
{
	public const string OWNER = "tests";
	public const string USER = "alice";
	public const string PASSWORD = "correct-horse";

	private readonly DirectoryInfo _folder = System.IO.Directory.CreateTempSubdirectory("policy-");
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly ServiceProvider _provider;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	public PolicyServer(Action<ISshServerBuilder>? configure = null, TimeProvider? timeProvider = null)
	{
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		Root = _folder.CreateSubdirectory("home").FullName;

		ServiceCollection services = new();

		if (timeProvider is not null)
		{
			services.AddSingleton(timeProvider);
		}

		ISshServerBuilder builder = services.AddSshServer();
		builder.UseListener(OWNER, Listener);
		builder.UsePasswordVerifier(OWNER, Passwords);
		builder.AddHostKey(OWNER, "test", _hostKey);
		builder.UseCommandHandler(OWNER, Commands);
		builder.UseShellHandler(OWNER, Commands);
		builder.ConfigureForwarding(static forwarding => forwarding.AddTcpForwarding(OWNER));
		builder.ConfigureChannels(channels =>
		{
			channels.AddSftpServer(OWNER, static options => options.Enabled = true);
			channels.UseSftpLocalFileSystem(OWNER, Root);
		});
		builder.ConfigureGovernance(governance => governance.AddAuditSink(OWNER, "recording", Audit));
		configure?.Invoke(builder);
		RemoteExclusions.SkipTheRunningTest();
		SeparatedTestServers.SeparateWhenAsked(services);
		_provider = services.BuildServiceProvider();
	}

	public SourceListener Listener { get; } = new();

	public AnyUserPassword Passwords { get; } = new();

	public RecordedCommands Commands { get; } = new();

	public RecordingSink Audit { get; } = new();

	/// <summary>Gets the folder the SFTP server serves.</summary>
	public string Root { get; }

	/// <summary>Gets a folder next to <see cref="Root"/> that no user of the SFTP server reaches.</summary>
	public string Outside => _folder.FullName;

	public static async Task<PolicyServer> StartAsync(
		CancellationToken cancellationToken,
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null)
	{
		PolicyServer server = new(configure, timeProvider);
		await server.StartServicesAsync(cancellationToken);

		return server;
	}

	/// <summary>Starts a server with the access policy and the given rules.</summary>
	[SuppressMessage("Design", "CA1068:CancellationToken parameters must come last", Justification = "The token comes first in every start of this double, before the parts a test adds.")]
	public static Task<PolicyServer> StartWithRulesAsync(
		CancellationToken cancellationToken,
		Action<SshAccessPolicyOptions> rules,
		Action<ISshServerBuilder>? configure = null,
		TimeProvider? timeProvider = null) =>
		StartAsync(
			cancellationToken,
			builder =>
			{
				builder.AddAccessPolicy(OWNER, "access", rules);
				configure?.Invoke(builder);
			},
			timeProvider);

	/// <summary>Validates the configuration and starts what the server registered, as a generic host does.</summary>
	public async Task StartServicesAsync(CancellationToken cancellationToken)
	{
		_provider.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	public async ValueTask DisposeAsync()
	{
		try
		{
			foreach (IHostedService service in _provider.GetServices<IHostedService>())
			{
				await service.StopAsync(new CancellationToken(canceled: true));
			}
		}
		finally
		{
			await _provider.DisposeAsync();
			await Listener.DisposeAsync();
			_hostKey.Dispose();
			_folder.Delete(recursive: true);
		}
	}
}
