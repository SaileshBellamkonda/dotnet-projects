// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the tests set the experimental protocol of an attempt and the settings of protocols

using GoldBull.NetTiller.Resilience.Lockout;

using Microsoft.Extensions.Configuration;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// The buckets of the endpoint protocols: a device has one for each protocol beside the one of its command line, and a protocol may have a size and a rate of its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketProtocolTests
{
	private const string NOT_A_KEY = "PerProtocol has a key that is not a protocol key: 1 to 32 ASCII letters, digits or hyphens that start with a letter.";

	private static ConnectionAttempt Over(string? protocol, string identity = "edge-1") => new()
	{
		Operation = TokenBucketFixtures.Attempt(identity).Operation,
		Number = 1,
		MaxAttempts = 1,
		Purpose = protocol is null ? ConnectionPurpose.Session : ConnectionPurpose.Endpoint,
		CredentialFingerprint = "fingerprint-1",
		Protocol = protocol,
	};

	private static TokenBucketGuard Guard(ManualTimeProvider clock, Action<TokenBucketProtocolOptions> configure, int burst = 2, int maxKeys = 100)
	{
		TokenBucketProtocolOptions protocols = new();
		configure(protocols);
		return new TokenBucketGuard(new TokenBucketOptions { Burst = burst, RefillInterval = TimeSpan.FromSeconds(10), MaxKeys = maxKeys }, clock, rejected: null, protocols: protocols);
	}

	private static Task<int> DrainAsync(TokenBucketGuard guard, string? protocol, string identity = "edge-1") => TokenBucketFixtures.AllowedInARowAsync(guard, Over(protocol, identity));

	[Fact]
	public async Task EachProtocol_HasABucketOfItsOwnBesideTheOneOfTheCommandLine()
	{
		// Arrange
		TokenBucketGuard guard = Guard(new ManualTimeProvider(), static _ => { });

		// Act
		int echo = await DrainAsync(guard, "echo");
		int commandLine = await DrainAsync(guard, protocol: null);
		int other = await DrainAsync(guard, "other");

		// Assert
		Assert.Equal([2, 2, 2], [echo, commandLine, other]);
		Assert.Equal(3, guard.TrackedKeys);
	}

	// The key of a command-line attempt is the domain, the site and the device, as it was before there were protocols.
	[Fact]
	public void TheKeyOfTheCommandLine_HasNoProtocol()
	{
		// Arrange
		BucketKey commandLine = new("lab", "ams", "edge-1");

		// Act and assert
		Assert.Null(commandLine.Protocol);
		Assert.Equal(commandLine, new BucketKey("lab", "AMS", "EDGE-1", Protocol: null));
		Assert.NotEqual(commandLine, commandLine with { Protocol = "echo" });
		Assert.NotEqual(commandLine with { Protocol = "echo" }, commandLine with { Protocol = "other" });
		Assert.Equal((commandLine with { Protocol = "echo" }).GetHashCode(), new BucketKey("lab", "ams", "edge-1", "echo").GetHashCode());
	}

	[Fact]
	public async Task AProtocolWithSettingsOfItsOwn_TakesThemAndTheOthersDoNot()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, static options =>
		{
			options.PerProtocol["echo"] = new TokenBucketProtocolLimit { Burst = 5, RefillInterval = TimeSpan.FromSeconds(1) };
			options.PerProtocol["Poll"] = new TokenBucketProtocolLimit { Burst = 4 };
		});

		// Act
		int[] first = [await DrainAsync(guard, "echo"), await DrainAsync(guard, "poll"), await DrainAsync(guard, "other"), await DrainAsync(guard, protocol: null)];
		clock.Advance(TimeSpan.FromSeconds(3));
		int[] afterThreeSeconds = [await DrainAsync(guard, "echo"), await DrainAsync(guard, "poll"), await DrainAsync(guard, "other"), await DrainAsync(guard, protocol: null)];
		clock.Advance(TimeSpan.FromSeconds(7));
		int[] afterTenSeconds = [await DrainAsync(guard, "echo"), await DrainAsync(guard, "poll"), await DrainAsync(guard, "other"), await DrainAsync(guard, protocol: null)];

		// Assert: a setting that an entry leaves out is the one of the bucket.
		Assert.Equal([5, 4, 2, 2], first);
		Assert.Equal([3, 0, 0, 0], afterThreeSeconds);
		Assert.Equal([5, 1, 1, 1], afterTenSeconds);
	}

	[Fact]
	public async Task ARefund_GoesToTheBucketOfTheProtocolUpToItsOwnBurst()
	{
		// Arrange
		TokenBucketGuard guard = Guard(new ManualTimeProvider(), static options => options.PerProtocol["echo"] = new TokenBucketProtocolLimit { Burst = 3 }, burst: 1);
		ConnectionAttempt echo = Over("echo");
		_ = await TokenBucketFixtures.AskAsync(guard, echo);

		// Act
		await TokenBucketFixtures.TellAsync(guard, echo, ConnectionAttemptResult.NotAttempted);
		await TokenBucketFixtures.TellAsync(guard, echo, ConnectionAttemptResult.NotAttempted);
		int allowed = await DrainAsync(guard, "echo");

		// Assert
		Assert.Equal(3, allowed);
	}

	// A full table drops the buckets that are full again, each by its own size and rate.
	[Fact]
	public async Task AFullTable_FindsTheFullBucketsByTheSettingsOfEachProtocol()
	{
		// Arrange
		ManualTimeProvider clock = new();
		TokenBucketGuard guard = Guard(clock, static options => options.PerProtocol["echo"] = new TokenBucketProtocolLimit { RefillInterval = TimeSpan.FromSeconds(1) }, burst: 1, maxKeys: 2);
		_ = await DrainAsync(guard, "echo");
		_ = await DrainAsync(guard, protocol: null);

		// Act
		bool atOnce = (await TokenBucketFixtures.AskAsync(guard, Over("other"))).Allowed;
		clock.Advance(TimeSpan.FromSeconds(1));
		bool afterOneSecond = (await TokenBucketFixtures.AskAsync(guard, Over("other"))).Allowed;

		// Assert
		Assert.False(atOnce);
		Assert.True(afterOneSecond);
		Assert.Equal(2, guard.TrackedKeys);
	}

	[Theory]
	[InlineData("")]
	[InlineData(" ")]
	[InlineData("canary_4711")]
	[InlineData("4711")]
	[InlineData("abcdefghijklmnopqrstuvwxyzabcdefg")]
	public void Validate_OfAKeyThatIsNotAProtocolKey_FailsWithFixedText(string key)
	{
		// Arrange
		TokenBucketProtocolOptions options = new();
		options.PerProtocol[key] = new TokenBucketProtocolLimit();

		// Act
		ValidateOptionsResult result = new TokenBucketProtocolOptionsValidator().Validate(name: null, options);

		// Assert
		Assert.Equal([NOT_A_KEY], result.Failures);
	}

	[Theory]
	[InlineData(0, null, "PerProtocol has an entry with a Burst that is not from 1 to 1000.")]
	[InlineData(1001, null, "PerProtocol has an entry with a Burst that is not from 1 to 1000.")]
	[InlineData(null, 0.0005, "PerProtocol has an entry with a RefillInterval that is not from one millisecond to one hour.")]
	[InlineData(null, 3601.0, "PerProtocol has an entry with a RefillInterval that is not from one millisecond to one hour.")]
	public void Validate_OfAnEntryOutsideTheLimits_FailsWithFixedText(int? burst, double? seconds, string expected)
	{
		// Arrange
		TokenBucketProtocolOptions options = new();
		options.PerProtocol["echo"] = new TokenBucketProtocolLimit { Burst = burst, RefillInterval = seconds is { } value ? TimeSpan.FromSeconds(value) : null };

		// Act
		ValidateOptionsResult result = new TokenBucketProtocolOptionsValidator().Validate(name: null, options);

		// Assert
		Assert.Equal([expected], result.Failures);
	}

	[Fact]
	public void Validate_OfValidEntries_SucceedsAndANullEntryFails()
	{
		// Arrange
		TokenBucketProtocolOptions valid = new();
		valid.PerProtocol["echo"] = new TokenBucketProtocolLimit { Burst = 1000, RefillInterval = TimeSpan.FromHours(1) };
		valid.PerProtocol["Poll-2"] = new TokenBucketProtocolLimit();
		TokenBucketProtocolOptions empty = new();
		empty.PerProtocol["echo"] = null!;

		// Act
		ValidateOptionsResult accepted = new TokenBucketProtocolOptionsValidator().Validate(name: null, valid);
		ValidateOptionsResult refused = new TokenBucketProtocolOptionsValidator().Validate(name: null, empty);

		// Assert
		Assert.True(accepted.Succeeded);
		Assert.Equal(["PerProtocol has an entry that is null."], refused.Failures);
	}

	// A host that binds the settings of the bucket, with the generated binder, must not meet the experimental diagnostic: generated code takes no pragma, so that this project builds without suppressing it is the check.
	[Fact]
	public void TheOptionsOfTheGuards_CanBeBoundByAHostThatSuppressesNothing()
	{
		// Arrange
		IConfiguration configuration = new ConfigurationBuilder()
			.AddInMemoryCollection(new Dictionary<string, string?> { ["Bucket:Burst"] = "7", ["Breaker:FailureThreshold"] = "4", ["Lockout:MaxRefusals"] = "2", ["Retry:MaxAttempts"] = "3" })
			.Build();
		TokenBucketOptions bucket = new();
		CircuitBreakerOptions breaker = new();
		LockoutGuardOptions lockout = new();
		ConnectRetryOptions retry = new();

		// Act
		configuration.GetSection("Bucket").Bind(bucket);
		configuration.GetSection("Breaker").Bind(breaker);
		configuration.GetSection("Lockout").Bind(lockout);
		configuration.GetSection("Retry").Bind(retry);

		// Assert
		Assert.Equal([7, 4, 2, 3], [bucket.Burst, breaker.FailureThreshold, lockout.MaxRefusals, retry.MaxAttempts]);
	}

	// The settings of protocols reach the guard of the container through the options of their own type, and are validated as the others are.
	[Fact]
	public async Task AddTokenBucket_GivesTheGuardTheSettingsOfTheProtocols()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options => options.Burst = 1));
		_ = services.Configure<TokenBucketProtocolOptions>(static options => options.PerProtocol["echo"] = new TokenBucketProtocolLimit { Burst = 3 });
		await using ServiceProvider provider = services.BuildServiceProvider();
		IConnectionGuard guard = provider.GetServices<IConnectionGuard>().Single();

		// Act
		int echo = 0;
		while (echo < 10 && (await guard.EvaluateAsync(Over("echo"), TestContext.Current.CancellationToken)).Allowed)
		{
			echo++;
		}

		// Assert
		Assert.Equal(3, echo);
	}

	[Fact]
	public void AddTokenBucket_RefusesSettingsOfAProtocolOutsideTheLimits()
	{
		// Arrange
		ServiceCollection services = new();
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddTokenBucket());
		_ = services.Configure<TokenBucketProtocolOptions>(static options => options.PerProtocol["echo"] = new TokenBucketProtocolLimit { Burst = 0 });
		using ServiceProvider provider = services.BuildServiceProvider();

		// Act
		OptionsValidationException failure = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IOptions<TokenBucketProtocolOptions>>().Value);

		// Assert
		Assert.Equal(["PerProtocol has an entry with a Burst that is not from 1 to 1000."], failure.Failures);
	}
}
