// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Net;
using System.Text;

using DotNet.Testcontainers.Builders;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.Workflow.Steps.Testing;

/// <summary>One SeaweedFS container with its S3 gateway, for the tests that need an S3 compatible server.</summary>
/// <remarks>
/// The gateway accepts only <see cref="AccessKey"/> with <see cref="SecretKey"/>, and is addressed path style. Without a
/// Docker engine nothing starts and <see cref="SkipReason"/> says why, so that the caller can skip its tests; with one, a
/// failure to start is thrown.
/// </remarks>
public sealed class SeaweedFsEmulator : IAsyncDisposable
{
	// SeaweedFS is under the Apache License 2.0
	private const string IMAGE = "chrislusf/seaweedfs:4.59@sha256:99e4fa17c0e5e449e75faa67957a6216b4c342f9c5ab868474c25d5f028c3aef";
	private const int S3_PORT = 8333;
	private const string CONFIG_PATH = "/etc/seaweedfs/s3.json";

	private readonly IContainer? _container;

	private SeaweedFsEmulator(IContainer? container, string? skipReason)
	{
		_container = container;
		SkipReason = skipReason;
	}

	/// <summary>Gets the access key the gateway accepts.</summary>
	/// <value>The access key the gateway accepts.</value>
	public static string AccessKey => "goldbull-test-access";

	/// <summary>Gets the secret key that belongs to <see cref="AccessKey"/>.</summary>
	/// <value>The secret key that belongs to <see cref="AccessKey"/>.</value>
	public static string SecretKey => "zq9-s3-secret-key";

	/// <summary>Gets why no server runs, or <see langword="null"/> when one does.</summary>
	/// <value>Why no server runs, or <see langword="null"/> when one does.</value>
	public string? SkipReason { get; }

	/// <summary>Gets the address of the S3 gateway.</summary>
	/// <value>The address of the S3 gateway.</value>
	/// <exception cref="InvalidOperationException">Thrown when no server runs.</exception>
	public Uri ServiceUrl => _container is null
		? throw new InvalidOperationException(SkipReason)
		: new UriBuilder(Uri.UriSchemeHttp, _container.Hostname, _container.GetMappedPublicPort(S3_PORT)).Uri;

	/// <summary>Starts a server when a Docker engine answers.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the running server, or one that only says why there is none.</returns>
	public static async Task<SeaweedFsEmulator> StartAsync(CancellationToken cancellationToken = default)
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync(cancellationToken).ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			return new SeaweedFsEmulator(null, engine.Reason ?? "No Docker engine is reachable.");
		}

		string config = $$"""
			{"identities":[{"name":"tests","credentials":[{"accessKey":"{{AccessKey}}","secretKey":"{{SecretKey}}"}],"actions":["Admin","Read","Write","List","Tagging"]}]}
			""";

		// An unsigned request is refused once the gateway serves and has read its identities
		IContainer container = new ContainerBuilder(IMAGE)
			.WithResourceMapping(Encoding.UTF8.GetBytes(config), FilePath.Of(CONFIG_PATH))
			.WithCommand("server", "-s3", $"-s3.config={CONFIG_PATH}")
			.WithPortBinding(S3_PORT, assignRandomHostPort: true)
			.WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request
				.ForPort(S3_PORT)
				.ForStatusCode(HttpStatusCode.Forbidden)))
			.Build();
		try
		{
			await container.StartAsync(cancellationToken).ConfigureAwait(false);
		}
		catch
		{
			await container.DisposeAsync().ConfigureAwait(false);
			throw;
		}

		return new SeaweedFsEmulator(container, null);
	}

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => _container?.DisposeAsync() ?? ValueTask.CompletedTask;
}
