// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using GoldBull.Workflow.Store.Internal;
using Microsoft.Extensions.Hosting;

namespace GoldBull.Workflow.Store;

/// <summary>
/// Proves the API key store's options are refused when they cannot verify a key, naming the option and quoting no value: by
/// the validator, by the host the store is registered in, and by the store itself.
/// </summary>
/// <remarks>Nothing here needs a database.</remarks>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal",
	Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class PostgreSqlApiKeyStoreOptionsValidatorTests
{
	private const string PEPPER_PATH = "PostgreSqlApiKeyStoreOptions.Pepper ";
	private const string VERSION_PATH = "PostgreSqlApiKeyStoreOptions.PepperVersion ";
	private const string ACCEPTED_PATH = "PostgreSqlApiKeyStoreOptions.AcceptedPeppers";

	/// <summary>31 bytes of the test pepper's text: one short.</summary>
	private const string SHORT_PEPPER = "MDEyMzQ1Njc4OWFiY2RlZjAxMjM0NTY3ODlhYmNkZQ==";

	[Fact]
	public void OptionsValidator_APepperAndThreeAcceptedPeppers_Succeeds()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.PepperVersion = 4;
		options.AcceptedPeppers = [Accepted(1), Accepted(2), Accepted(3)];

		Assert.True(Validate(options).Succeeded);
	}

	[Fact]
	public void OptionsValidator_APepperLongerThanTheMac_Succeeds()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.Pepper = Convert.ToBase64String(new byte[200]);

		Assert.True(Validate(options).Succeeded);
	}

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("   ")]
	[InlineData("this is not base64 at all, however long it is made")]
	[InlineData(SHORT_PEPPER)]
	public void OptionsValidator_AMissingOrShortPepper_FailsNamingTheOption(string? pepper)
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.Pepper = pepper;

		string failure = Assert.Single(Failures(options));

		Assert.StartsWith(PEPPER_PATH, failure, StringComparison.Ordinal);
		if (!string.IsNullOrWhiteSpace(pepper))
		{
			Assert.DoesNotContain(pepper, failure, StringComparison.Ordinal);
		}
	}

	[Theory]
	[InlineData((short)0)]
	[InlineData((short)-7)]
	public void OptionsValidator_AVersionBelowOne_FailsNamingTheOption(short version)
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.PepperVersion = version;

		Assert.StartsWith(VERSION_PATH, Assert.Single(Failures(options)), StringComparison.Ordinal);
	}

	[Fact]
	public void OptionsValidator_TheCurrentVersionAmongTheAcceptedOnes_Fails()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.AcceptedPeppers = [Accepted(1)];

		Assert.StartsWith(ACCEPTED_PATH + "[0].Version ", Assert.Single(Failures(options)), StringComparison.Ordinal);
	}

	[Fact]
	public void OptionsValidator_ADuplicateAcceptedVersion_Fails()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.AcceptedPeppers = [Accepted(2), Accepted(2)];

		Assert.StartsWith(ACCEPTED_PATH + "[1].Version ", Assert.Single(Failures(options)), StringComparison.Ordinal);
	}

	[Fact]
	public void OptionsValidator_FourAcceptedPeppers_Fails()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.AcceptedPeppers = [Accepted(2), Accepted(3), Accepted(4), Accepted(5)];

		Assert.StartsWith(ACCEPTED_PATH + " ", Assert.Single(Failures(options)), StringComparison.Ordinal);
	}

	[Fact]
	public void OptionsValidator_ABadAcceptedEntry_FailsNamingItsPlace()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.AcceptedPeppers = [new() { Version = 0, Value = SHORT_PEPPER }, null!];

		List<string> failures = Failures(options);

		Assert.Collection(
			failures,
			static failure => Assert.StartsWith(ACCEPTED_PATH + "[0].Version ", failure, StringComparison.Ordinal),
			static failure => Assert.StartsWith(ACCEPTED_PATH + "[0].Value ", failure, StringComparison.Ordinal),
			static failure => Assert.StartsWith(ACCEPTED_PATH + "[1] ", failure, StringComparison.Ordinal));
		Assert.All(failures, static failure => Assert.DoesNotContain(SHORT_PEPPER, failure, StringComparison.Ordinal));
	}

	[Fact]
	public void OptionsValidator_AnAcceptedListSetToNull_Fails()
	{
		PostgreSqlApiKeyStoreOptions options = Valid();
		options.AcceptedPeppers = null!;

		Assert.StartsWith(ACCEPTED_PATH + " ", Assert.Single(Failures(options)), StringComparison.Ordinal);
	}

	[Fact]
	public void OptionsValidator_AnUnsupportedPlatform_FailsSayingWhereTheStoreRuns_AndStillChecksTheRest()
	{
		PostgreSqlApiKeyStoreOptions options = new();

		ValidateOptionsResult result = new PostgreSqlApiKeyStoreOptionsValidator(isSupported: false).Validate(null, options);

		Assert.True(result.Failed);
		Assert.Collection(
			result.Failures!,
			static failure =>
			{
				Assert.Contains("HMAC-SHA3-256", failure, StringComparison.Ordinal);
				Assert.Contains("build 25324", failure, StringComparison.Ordinal);
			},
			static failure => Assert.StartsWith(PEPPER_PATH, failure, StringComparison.Ordinal));
	}

	[Fact]
	public void OptionsValidator_AsTheContainerBuildsIt_AsksThePlatform()
	{
		ValidateOptionsResult result = new PostgreSqlApiKeyStoreOptionsValidator().Validate(null, Valid());

		Assert.Equal(HMACSHA3_256.IsSupported, result.Succeeded);
	}

	[Fact]
	public async Task AddPostgreSqlApiKeyStore_WithoutAPepper_FailsAtHostStart()
	{
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		builder.Services.AddPostgreSqlApiKeyStore(static options => { });
		using IHost host = builder.Build();

		// Nothing resolves the store: the start alone has to refuse.
		OptionsValidationException exception = await Assert.ThrowsAsync<OptionsValidationException>(
			() => host.StartAsync(TestContext.Current.CancellationToken)).ConfigureAwait(true);

		Assert.Contains(exception.Failures, static failure => failure.StartsWith(PEPPER_PATH, StringComparison.Ordinal));
	}

	[Fact]
	public async Task AddPostgreSqlApiKeyStore_WithAPepper_Starts()
	{
		Assert.SkipUnless(HMACSHA3_256.IsSupported, ApiKeyStoreTestPlatform.SKIP_REASON);
		HostApplicationBuilder builder = Host.CreateApplicationBuilder();
		builder.Services.AddPostgreSqlApiKeyStore(static options => options.Pepper = ApiKeyStoreTestPlatform.TEST_PEPPER);
		using IHost host = builder.Build();

		await host.StartAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
		await host.StopAsync(TestContext.Current.CancellationToken).ConfigureAwait(true);
	}

	[Theory]
	[InlineData(null)]
	[InlineData(SHORT_PEPPER)]
	public async Task Constructor_WithoutAValidPepper_Throws(string? pepper)
	{
		NpgsqlDataSource dataSource = NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Username=nobody;Password=nobody");
		await using (dataSource.ConfigureAwait(true))
		{
			ArgumentException exception = Assert.Throws<ArgumentException>(
				() => ApiKeyStoreTestPlatform.CreateStore(dataSource, new PostgreSqlApiKeyStoreOptions { Pepper = pepper }));

			Assert.Contains(PEPPER_PATH, exception.Message, StringComparison.Ordinal);
			Assert.DoesNotContain(SHORT_PEPPER, exception.Message, StringComparison.Ordinal);
		}
	}

	[Fact]
	public void ThePlatformsCiTestsOnProvideHmacSha3()
	{
		// The tests that hash skip where the platform cannot; CI runs them on Linux, where a skip would hide them.
		if (OperatingSystem.IsLinux())
		{
			Assert.True(HMACSHA3_256.IsSupported);
		}
	}

	private static PostgreSqlApiKeyStoreOptions Valid() => new() { Pepper = ApiKeyStoreTestPlatform.TEST_PEPPER };

	private static PostgreSqlApiKeyStorePepper Accepted(short version) => new() { Version = version, Value = ApiKeyStoreTestPlatform.TEST_PEPPER };

	private static ValidateOptionsResult Validate(PostgreSqlApiKeyStoreOptions options)
		=> new PostgreSqlApiKeyStoreOptionsValidator(isSupported: true).Validate(null, options);

	private static List<string> Failures(PostgreSqlApiKeyStoreOptions options)
	{
		ValidateOptionsResult result = Validate(options);

		Assert.True(result.Failed);
		List<string> failures = [.. result.Failures!];
		Assert.All(failures, static failure => Assert.DoesNotContain(ApiKeyStoreTestPlatform.TEST_PEPPER, failure, StringComparison.Ordinal));
		return failures;
	}
}
