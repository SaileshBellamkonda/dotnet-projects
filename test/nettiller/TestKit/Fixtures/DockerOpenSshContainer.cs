// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using DotNet.Testcontainers.Images;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>An <see cref="IOpenSshContainer"/> that is a real Testcontainers container.</summary>
/// <param name="container">The container.</param>
internal sealed class DockerOpenSshContainer(IContainer container) : IOpenSshContainer
{
	/// <inheritdoc/>
	public IContainer? Container => container;

	/// <inheritdoc/>
	public string Hostname => container.Hostname;

	/// <inheritdoc/>
	public int GetMappedPublicPort(int containerPort) => container.GetMappedPublicPort(containerPort);

	/// <inheritdoc/>
	public Task StartAsync(CancellationToken cancellationToken) => container.StartAsync(cancellationToken);

	/// <inheritdoc/>
	public Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken) => container.ExecAsync(command, cancellationToken);

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => container.DisposeAsync();
}
