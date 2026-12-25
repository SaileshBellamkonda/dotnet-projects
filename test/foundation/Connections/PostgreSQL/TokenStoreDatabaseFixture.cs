// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Connections.PostgreSQL;

/// <summary>Starts one PostgreSQL container and applies the <c>core</c> and <c>connections</c> scripts of the repository to it.</summary>
/// <remarks>Without a Docker engine nothing starts and every test that asks for the server skips; with one, a failure to start fails the tests.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit needs a public fixture type.")]
public sealed class TokenStoreDatabaseFixture : IAsyncLifetime
{
	private PostgreSqlContainer? _container;
	private string? _skipReason;

	public async ValueTask InitializeAsync()
	{
		DockerEngineStatus engine = await DockerEngineProbe.CheckAsync().ConfigureAwait(false);
		if (!engine.IsAvailable)
		{
			_skipReason = engine.Reason ?? "No Docker engine is reachable.";
			return;
		}

		_container = new PostgreSqlBuilder("postgres:16-alpine").Build();
		using CancellationTokenSource limit = new(TimeSpan.FromMinutes(5));
		await _container.StartAsync(limit.Token).ConfigureAwait(false);

		using NpgsqlDataSource dataSource = NpgsqlDataSource.Create(_container.GetConnectionString());
		foreach (string script in Scripts("core").Concat(Scripts("connections")))
		{
			using NpgsqlCommand command = dataSource.CreateCommand(script);
			_ = await command.ExecuteNonQueryAsync(limit.Token).ConfigureAwait(false);
		}
	}

	internal string RequireConnectionString()
	{
		if (_skipReason is not null)
		{
			Assert.Skip(_skipReason);
		}

		return _container!.GetConnectionString();
	}

	public async ValueTask DisposeAsync()
	{
		if (_container is not null)
		{
			await _container.DisposeAsync().ConfigureAwait(false);
		}
	}

	// In the order of their numbers; a folder that is not there yet has none
	internal static IEnumerable<string> Scripts(string schema)
	{
		DirectoryInfo? root = new(AppContext.BaseDirectory);
		while (root is not null && !File.Exists(Path.Combine(root.FullName, "dotnet-projects.slnx")))
		{
			root = root.Parent;
		}

		string folder = Path.Combine(root?.FullName ?? throw new InvalidOperationException("The repository root was not found."), "database", "postgresql", schema);
		return Directory.Exists(folder)
			? Directory.GetFiles(folder, "*.pgsql").Order(StringComparer.Ordinal).Select(File.ReadAllText)
			: [];
	}
}
