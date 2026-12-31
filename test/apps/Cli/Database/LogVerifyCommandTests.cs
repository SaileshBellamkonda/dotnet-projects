// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.LogMgmt.Evidence;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

using Npgsql;

namespace GoldBull.Apps.Cli.Database;

/// <summary>The <c>verify-logs</c> command against a real server: its exit codes and what it prints.</summary>
/// <param name="server">The shared PostgreSQL server.</param>
[Trait("Category", "Docker")]
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogVerifyCommandTests(DatabaseServerFixture server) : IClassFixture<DatabaseServerFixture>, IDisposable
{
	private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("verify-logs-");

	private readonly ECDsa _key = ECDsa.Create(ECCurve.NamedCurves.nistP384);

	private static CancellationToken Token => TestContext.Current.CancellationToken;

	/// <inheritdoc/>
	public void Dispose()
	{
		_key.Dispose();
		_folder.Delete(recursive: true);
	}

	[Fact]
	public async Task VerifyLogs_ReportsIntactThenAlteredRowsAsync()
	{
		(string database, string published) = await SealedAsync();

		ToolRun intact = await VerifyAsync(database, "--public-key", Key(_key), "--published", published);
		await Sql.RunAsync(database, "SET session_replication_role = replica; UPDATE logging.logs SET message = 'other'", Token);
		ToolRun altered = await VerifyAsync(database, "--public-key", Key(_key));

		Assert.Equal((0, "checkpoints: 1\npublished copies compared: yes\nintact\n", string.Empty), (intact.ExitCode, intact.Output, intact.Error));
		Assert.Equal(3, altered.ExitCode);
		Assert.Contains("published copies compared: no\nRowsAltered checkpoint=1 month=logs_2020_01\naltered\n", altered.Output, StringComparison.Ordinal);
	}

	[Fact]
	public async Task VerifyLogs_AnUntrustedKey_ProvesNothingAsync()
	{
		(string database, _) = await SealedAsync();
		using ECDsa other = ECDsa.Create(ECCurve.NamedCurves.nistP384);

		ToolRun run = await VerifyAsync(database, "--public-key", Key(other));

		Assert.Equal(4, run.ExitCode);
		Assert.Contains("UnknownKey checkpoint=1\nnot proven\n", run.Output, StringComparison.Ordinal);
	}

	[Theory]
	[InlineData(null, "needs --public-key")]
	[InlineData("missing.pem", "cannot be read")]
	[InlineData("words.pem", "not an ECDSA P-384 public key")]
	public async Task VerifyLogs_WithoutAUsableKey_IsAUsageErrorAsync(string? file, string message)
	{
		await File.WriteAllTextAsync(Path.Combine(_folder.FullName, "words.pem"), "words", Token);
		string[] key = file is null ? [] : ["--public-key", Path.Combine(_folder.FullName, file)];

		ToolRun run = await ToolProcess.RunAsync("Host=localhost;Password=secret-word", ["verify-logs", .. key]);

		Assert.Equal(2, run.ExitCode);
		Assert.Contains(message, run.Error, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-word", run.Output + run.Error, StringComparison.Ordinal);
	}

	[Fact]
	public async Task VerifyLogs_AMissingPublishedFile_IsAUsageErrorAsync()
	{
		ToolRun run = await ToolProcess.RunAsync(
			"Host=localhost", "verify-logs", "--public-key", Key(_key), "--published", Path.Combine(_folder.FullName, "none"));

		Assert.Equal(2, run.ExitCode);
		Assert.Contains("published", run.Error, StringComparison.Ordinal);
	}

	private static Task<ToolRun> VerifyAsync(string database, params string[] options)
		=> ToolProcess.RunAsync(database, ["verify-logs", .. options]);

	private string Key(ECDsa key)
	{
		string path = Path.Combine(_folder.FullName, Guid.NewGuid().ToString("N") + ".pem");
		File.WriteAllText(path, key.ExportSubjectPublicKeyInfoPem());

		return path;
	}

	// A database with one entry of 2020, sealed and published by the hosted service.
	private async Task<(string Database, string Published)> SealedAsync()
	{
		string database = await server.CreateDatabaseAsync(Token).ConfigureAwait(true);
		ToolRun apply = await ToolProcess.RunAsync(database, "apply", "--schema", "logging").ConfigureAwait(true);
		Assert.Equal((0, string.Empty), (apply.ExitCode, apply.Error));
		await Sql.RunAsync(
			database,
			"CREATE TABLE logging.logs_2020_01 PARTITION OF logging.logs FOR VALUES FROM ('2020-01-01+00') TO ('2020-02-01+00');"
			+ "INSERT INTO logging.logs (application_id, timestamp, level, message, created_at) "
			+ "VALUES ('11111111-2222-3333-4444-555555555555', '2020-01-15+00', 'Error', 'm', '2020-01-15+00')",
			Token).ConfigureAwait(true);

		string published = Path.Combine(_folder.FullName, "published.jsonl");
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create(database);
		await using (dataSource.ConfigureAwait(true))
		{
			ServiceCollection services = new();
			services.AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
			services.AddSingleton(dataSource);
			services.AddSingleton<ILogCheckpointSigner>(new EcdsaLogCheckpointSigner(_key));
			services.AddSingleton<ILogCheckpointPublisher>(new FileLogCheckpointPublisher(published));
			services.AddLogManagementPostgreSqlCheckpoints();
			ServiceProvider provider = services.BuildServiceProvider();
			await using (provider.ConfigureAwait(true))
			{
				List<IHostedService> hosted = [.. provider.GetServices<IHostedService>()];
				foreach (IHostedService service in hosted)
				{
					await service.StartAsync(Token).ConfigureAwait(true);
				}

				for (int attempt = 0; attempt < 600 && !File.Exists(published); attempt++)
				{
					await Task.Delay(TimeSpan.FromMilliseconds(100), Token).ConfigureAwait(true);
				}

				foreach (IHostedService service in hosted)
				{
					await service.StopAsync(Token).ConfigureAwait(true);
				}
			}
		}

		return (database, published);
	}
}
