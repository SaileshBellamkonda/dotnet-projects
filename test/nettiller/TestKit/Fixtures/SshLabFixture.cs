// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using DotNet.Testcontainers.Containers;

using IContainer = DotNet.Testcontainers.Containers.IContainer;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// Class fixture of the "lab" rows: gives a test class an OpenSSH container of its own, started on first use, that the class may reconfigure (see <see cref="SshLab"/>).
/// </summary>
/// <remarks>
/// <para>
/// It wraps a <see cref="SshTargetFixture"/> that nobody else shares (the bastion of the jump host test does the same), so it inherits the whole contract of that fixture: no Docker engine is a skip, a
/// container that cannot be started or reached on an engine that answers is a failure, a bring-your-own host is skipped (a test that reconfigures <c>sshd</c> needs its own container), and nothing starts before
/// a test asks. The classes that use it share <see cref="SshLabCollection"/> so that the containers of two lab classes are never up at the same time and the timing-sensitive rows are not run under the load of
/// their neighbours.
/// </para>
/// <para>
/// The container is disposed with the class; the state a test changes is restored by the test itself (<see cref="SshLab.RestoreAsync"/>), because the next test of the class needs the server as it was, not
/// as a failed test left it.
/// </para>
/// </remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xunit injects a class fixture into the constructor of public test classes, which forces it to be public.")]
public sealed class SshLabFixture : IAsyncLifetime
{
	private static readonly TimeSpan _snapshotTimeout = TimeSpan.FromSeconds(60);

	private readonly SshTargetFixture _server = new();

	private readonly Lock _sync = new();

	private Task<SshLab>? _lab;

	/// <inheritdoc/>
	public ValueTask InitializeAsync() => ValueTask.CompletedTask; // Deliberately empty: nothing may start before a test that needs the lab asks for it.

	/// <summary>
	/// Returns the lab for a test, or ends the test: skipped when there is no container (no Docker engine answers, or the target is a bring-your-own host), failed when the container cannot be started or reached
	/// on an engine that answers.
	/// </summary>
	/// <returns>The lab, with its original state saved.</returns>
	public async Task<SshLab> RequireAsync()
	{
		(SshTarget target, IContainer container) = await _server.RequireContainerAsync();

		Task<SshLab> lab;
		lock (_sync)
		{
			_lab ??= Task.Run(() => CreateAsync(target, container), CancellationToken.None);
			lab = _lab;
		}

		return await lab.WaitAsync(TestContext.Current.CancellationToken);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		Task<SshLab>? lab;
		lock (_sync)
		{
			lab = _lab;
		}

		if (lab is not null)
		{
			try
			{
				_ = await lab.WaitAsync(_snapshotTimeout);
			}
			catch (Exception ex) when (ex is not OutOfMemoryException)
			{
				_ = ex; // The test that asked for the lab has already reported it; the container is disposed below either way.
			}
		}

		await _server.DisposeAsync();
	}

	private static async Task<SshLab> CreateAsync(SshTarget target, IContainer container)
	{
		using CancellationTokenSource limit = new(_snapshotTimeout);
		SshLab lab = new(target, container);
		await lab.SnapshotAsync(limit.Token);
		return lab;
	}
}

/// <summary>
/// The name of the xunit collection that every class using <see cref="SshLabFixture"/> belongs to: classes of a collection run one after the other.
/// </summary>
internal static class SshLabCollection
{
	/// <summary>The collection name.</summary>
	public const string NAME = "SshLab";
}
