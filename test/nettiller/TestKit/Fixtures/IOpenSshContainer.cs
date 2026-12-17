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

/// <summary>
/// The part of a throwaway OpenSSH container that <see cref="SshTargetFixture"/> uses, so that what the fixture does when the container cannot be started, prepared or reached is testable
/// without Docker.
/// </summary>
internal interface IOpenSshContainer : IAsyncDisposable
{
	/// <summary>Gets the Testcontainers container behind this one, for the tests that reconfigure the server; <see langword="null"/> for a test double.</summary>
	IContainer? Container { get; }

	/// <summary>Gets the host name to reach the published ports at.</summary>
	string Hostname { get; }

	/// <summary>Gets the host port that a container port is published on.</summary>
	/// <param name="containerPort">The port inside the container.</param>
	/// <returns>The port on the host.</returns>
	int GetMappedPublicPort(int containerPort);

	/// <summary>Starts the container and waits until it is ready.</summary>
	/// <param name="cancellationToken">A token that abandons the start.</param>
	/// <returns>A task that completes when the container is ready.</returns>
	Task StartAsync(CancellationToken cancellationToken);

	/// <summary>Runs a command inside the container.</summary>
	/// <param name="command">The command and its arguments.</param>
	/// <param name="cancellationToken">A token that abandons the command.</param>
	/// <returns>Its output and exit code.</returns>
	Task<ExecResult> ExecAsync(IList<string> command, CancellationToken cancellationToken);
}
