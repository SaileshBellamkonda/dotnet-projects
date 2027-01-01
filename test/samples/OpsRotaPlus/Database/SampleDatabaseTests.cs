// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.OpsRotaPlus.Samples.Database;

/// <summary>The choice of the database, without a container engine.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SampleDatabaseTests
{
	[Fact]
	public async Task AGivenDatabaseThatCannotBeReached_StopsTheSampleWithoutShowingThePassword()
	{
		const string connectionString = "Host=db.example.invalid;Database=sample;Username=sample;Password=not-to-be-shown";

		SampleStartupException exception = await Assert.ThrowsAsync<SampleStartupException>(
			() => SampleDatabase.OpenAsync(connectionString, [SampleSchema.Core], TestContext.Current.CancellationToken));

		Assert.Contains(SampleDatabase.ConnectionStringKey, exception.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("not-to-be-shown", exception.Message, StringComparison.Ordinal);
	}
}
