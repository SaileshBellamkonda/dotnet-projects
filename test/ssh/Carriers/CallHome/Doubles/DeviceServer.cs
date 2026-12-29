// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Ssh.Carriers.CallHome.Doubles;

/// <summary>A device that calls home: the server library, listening on a loopback port that nobody uses.</summary>
internal sealed class DeviceServer : IAsyncDisposable
{
	public const string PASSWORD = "correct-horse";

	private readonly SshEcdsaPrivateKey _hostKey = new(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	private readonly ServiceProvider _provider;

	public DeviceServer()
	{
		ServiceCollection services = new();
		services.AddSshServer()
			.UpdateListenOptions("tests", static listen =>
			{
				listen.Addresses.Add("127.0.0.1");
				listen.Port = 0;
			})
			.AddHostKey("tests", "test", _hostKey)
			.UsePasswordVerifier("tests", new Password())
			.AddAuthorizationPolicy("tests", "test", new Allow());
		_provider = services.BuildServiceProvider();
	}

	public SshPublicKey HostKey => _hostKey.PublicKey;

	public ISshCarrierServer CarrierServer => _provider.GetRequiredService<ISshCarrierServer>();

	public async Task StartAsync(CancellationToken cancellationToken)
	{
		foreach (IHostedService service in _provider.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken);
		}
	}

	public async ValueTask DisposeAsync()
	{
		await _provider.DisposeAsync();
		_hostKey.Dispose();
	}

	private sealed class Password : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class Allow : ISshAuthorizationPolicy
	{
		public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(SshAuthorizationDecision.Allow);
	}
}
