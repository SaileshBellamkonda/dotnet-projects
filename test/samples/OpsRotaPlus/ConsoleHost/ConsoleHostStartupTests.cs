// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.OpsRotaPlus.Samples.Database;

namespace GoldBull.OpsRotaPlus.ConsoleHost;

/// <summary>Where the sample refuses to start, before any database is touched.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class ConsoleHostStartupTests
{
	// A database that cannot be reached: the refusal has to come first.
	private const string DATABASE = "--Sample:PostgreSql:ConnectionString=Host=db.example.invalid;Database=sample";

	[Theory]
	[InlineData("Development", "--Sample:Url=http://0.0.0.0:5290", "Sample:Url")]
	[InlineData("Development", "--Sample:Url=http://rota.example.invalid:5290", "Sample:Url")]
	[InlineData("Development", "--Kestrel:Endpoints:Any:Url=http://0.0.0.0:5290", "Kestrel:Endpoints")]
	[InlineData("Production", "--Sample:Url=http://localhost:5290", "Development")]
	public async Task OutsideDevelopmentOrOffThisMachine_TheSampleDoesNotStart(string environment, string argument, string named)
	{
		SampleStartupException exception = await Assert.ThrowsAsync<SampleStartupException>(
			() => Program.StartAsync([$"--environment={environment}", argument, DATABASE], TestContext.Current.CancellationToken));

		Assert.Contains(named, exception.Message, StringComparison.Ordinal);
	}
}
