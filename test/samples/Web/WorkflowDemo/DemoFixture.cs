// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Web.WorkflowDemo;

/// <summary>The tests that share one running demo, and so one database container.</summary>
[CollectionDefinition(NAME)]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit collection definitions must be public.")]
[SuppressMessage("Naming", "CA1711:Identifiers should not have incorrect suffix", Justification = "An xUnit collection definition is named for what it is.")]
public sealed class DemoCollection : ICollectionFixture<DemoFixture>
{
	/// <summary>The collection's name.</summary>
	public const string NAME = "demo";
}

/// <summary>
/// The demo as a person starts it, on free ports and without seeded runs: a PostgreSQL container of its own with the
/// schema the demo applies. Skips when no container engine answers; fails when one does and the demo cannot start.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit fixtures must be public.")]
public sealed class DemoFixture : IAsyncLifetime
{
	private RunningDemo? _demo;

	private string? _skipReason;

	/// <summary>Gets the running demo, or skips the calling test when no container engine answers.</summary>
	internal RunningDemo Demo
	{
		get
		{
			if (_skipReason is not null)
			{
				Assert.Skip(_skipReason);
			}

			return _demo ?? throw new InvalidOperationException("The fixture has not been initialized.");
		}
	}

	/// <summary>The command line of a demo for a test: Development, free ports, no seeded runs, a container.</summary>
	/// <param name="more">Further settings, which win over these.</param>
	/// <returns>The arguments.</returns>
	internal static string[] Arguments(params string[] more) =>
	[
		"--environment=Development",
		"--Demo:Api:Url=http://127.0.0.1:0",
		"--Demo:Ui:Url=http://127.0.0.1:0",
		"--Demo:PostgreSql:ConnectionString=",
		"--Demo:Seed=false",
		.. more,
	];

	/// <inheritdoc/>
	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_demo = await Program.StartAsync(Arguments()).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		if (_demo is not null)
		{
			await _demo.DisposeAsync().ConfigureAwait(false);
		}
	}
}
