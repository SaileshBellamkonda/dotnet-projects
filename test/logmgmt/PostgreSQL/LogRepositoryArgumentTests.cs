// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.LogMgmt;

/// <summary>
/// Proves <see cref="LogRepository"/> refuses a missing argument before it reaches for the database; no server is needed.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class LogRepositoryArgumentTests
{
	[Fact]
	public async Task WriteAsync_WithoutAnEntry_ThrowsArgumentNullException()
	{
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1");
		LogRepository repository = new(dataSource, NullLogger<LogRepository>.Instance);

		ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(
			() => repository.WriteAsync((LogEntry)null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("logEntry", exception.ParamName);
	}

	[Fact]
	public async Task WriteAsync_WithoutABatch_ThrowsArgumentNullException()
	{
		await using NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1");
		LogRepository repository = new(dataSource, NullLogger<LogRepository>.Instance);

		ArgumentNullException exception = await Assert.ThrowsAsync<ArgumentNullException>(
			() => repository.WriteAsync((IReadOnlyList<LogEntry>)null!, TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Equal("logEntries", exception.ParamName);
	}
}
