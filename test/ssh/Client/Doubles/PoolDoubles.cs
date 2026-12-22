// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GoldBull.Ssh.Client.Doubles;

/// <summary>A client set up for the pool tests: it accepts every host key and reaches a serving server.</summary>
internal static class PoolClient
{
	public static TestClient Create(
		ServingServer server,
		Action<ISshClientBuilder>? configure = null,
		TimeProvider? time = null,
		ILoggerFactory? log = null) => new(
			server.Connector,
			builder =>
			{
				builder.UseUnknownHostKeyPolicy(TestClient.OWNER, new AcceptingUnknownKeys());
				configure?.Invoke(builder);
			},
			services =>
			{
				if (time is not null)
				{
					services.AddSingleton(time);
				}

				if (log is not null)
				{
					services.AddSingleton(log);
				}
			});

	/// <summary>Makes an identity with credentials of its own, so two calls give two identities.</summary>
	public static SshConnectionIdentity Identity(string hostName = TestServer.HOST, string userName = TestServer.USER) => new()
	{
		HostName = hostName,
		UserName = userName,
		Credentials = new SshCredentialSet { Methods = [new PasswordMethod(TestServer.PASSWORD)] },
	};
}

/// <summary>A reconnect policy of a consumer: it keeps what it was asked and gives the delay of the test.</summary>
internal sealed class RecordingReconnectPolicy(TimeSpan? delay) : ISshReconnectPolicy
{
	public ConcurrentQueue<SshReconnectAttempt> Attempts { get; } = new();

	public TimeSpan? GetDelay(SshReconnectAttempt attempt)
	{
		Attempts.Enqueue(attempt);

		return delay;
	}
}

/// <summary>A pool policy of a consumer that never reuses a connection.</summary>
internal sealed class NeverReusing : ISshPoolPolicy
{
	private int _calls;

	public int Calls => Volatile.Read(ref _calls);

	public bool CanReuse(SshPooledConnectionInfo connection)
	{
		Interlocked.Increment(ref _calls);

		return false;
	}
}

/// <summary>A jitter source whose random part is always zero.</summary>
internal sealed class NoJitter : Random
{
	public override double NextDouble() => 0;
}
