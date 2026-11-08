// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.AspNetCore.Builder;

namespace GoldBull.Integration.NetTiller.Standalone;

/// <summary>
/// The standalone guarantee: <c>ValidateOnStart</c> in the standalone application: an invalid credential domain stops the host at start with a message that names the domain, instead of
/// surfacing on the first request in production.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class StandaloneOptionsValidationTests
{
	private const int TIMEOUT_MILLISECONDS = 60_000;

	private const int ANY_PORT = 4222;

	#region ValidateOnStart

	/// <summary>
	/// Verifies that an invalid keyed domain fails the host start with an <see cref="OptionsValidationException"/> for that domain, and that every failure of the domain
	/// carries the <c>[lab]</c> key prefix, so the operator knows which domain to fix.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StartAsync_WithAnInvalidKeyedDomain_FailsWithTheKeyPrefixedMessage()
	{
		// Arrange
		Dictionary<string, string?> entries = StandaloneApp.Configuration(ANY_PORT, ANY_PORT);
		entries["NetTiller:Lab:MaxConcurrentSessionsPerDevice"] = "0";
		entries["NetTiller:Lab:ReadTimeout"] = "-00:00:01";
		await using WebApplication app = StandaloneApp.Build(entries, new ConcurrentQueue<string>());

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(StandaloneApp.LAB_KEY, failure.OptionsName);
		Assert.Equal(typeof(NetTillerOptions), failure.OptionsType);
		Assert.Equal(2, failure.Failures.Count());
		Assert.All(failure.Failures, static message => Assert.StartsWith("[lab] ", message, StringComparison.Ordinal));
		Assert.Contains(failure.Failures, static message => message.Contains("MaxConcurrentSessionsPerDevice must be at least 1", StringComparison.Ordinal));
		Assert.Contains(failure.Failures, static message => message.Contains("ReadTimeout must be positive", StringComparison.Ordinal));
	}

	/// <summary>
	/// Verifies that an invalid default domain fails the host start too, with its failures unprefixed (the default domain has no key).
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StartAsync_WithAnInvalidDefaultDomain_FailsWithUnprefixedMessages()
	{
		// Arrange
		Dictionary<string, string?> entries = StandaloneApp.Configuration(ANY_PORT, ANY_PORT);
		entries["NetTiller:Port"] = "0";
		await using WebApplication app = StandaloneApp.Build(entries, new ConcurrentQueue<string>());

		// Act
		OptionsValidationException failure = await Assert.ThrowsAsync<OptionsValidationException>(() => app.StartAsync(TestContext.Current.CancellationToken));

		// Assert
		Assert.Equal(Options.DefaultName, failure.OptionsName);
		string message = Assert.Single(failure.Failures);
		Assert.Equal("Port 0 is out of range (1-65535).", message);
	}

	/// <summary>
	/// Verifies that when both domains are invalid the start reports both, each with its own prefix: nothing is fixed one restart at a time.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task StartAsync_WithBothDomainsInvalid_ReportsEachDomain()
	{
		// Arrange
		Dictionary<string, string?> entries = StandaloneApp.Configuration(ANY_PORT, ANY_PORT);
		entries["NetTiller:Port"] = "0";
		entries["NetTiller:Lab:Port"] = "70000";
		await using WebApplication app = StandaloneApp.Build(entries, new ConcurrentQueue<string>());

		// Act
		Exception failure = await Assert.ThrowsAnyAsync<Exception>(() => app.StartAsync(TestContext.Current.CancellationToken));

		// Assert
		string text = failure is AggregateException aggregate ? string.Join(" | ", aggregate.InnerExceptions.Select(static inner => inner.Message)) : failure.Message;
		TestContext.Current.TestOutputHelper?.WriteLine($"{failure.GetType().Name}: {text}");
		Assert.Contains("Port 0 is out of range", text, StringComparison.Ordinal);
		Assert.Contains("[lab] Port 70000 is out of range", text, StringComparison.Ordinal);
	}

	#endregion
}
