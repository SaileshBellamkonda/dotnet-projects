// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Sqs;

/// <summary>
/// Neither key leaves the step, the log or the tester when the client repeats them. A real service cannot be made to repeat a key, so the
/// client seam does.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SqsSendRedactionTests
{
	private static CancellationToken Token => TestContext.Current.CancellationToken;

	private const string REPEATED = $"The key '{SqsStepsHost.ACCESS_KEY}' with '{SqsStepsHost.SECRET_KEY}' was refused";

	[Theory]
	[InlineData(false, false)]
	[InlineData(false, true)]
	[InlineData(true, false)]
	[InlineData(true, true)]
	public async Task SendV1Async_SecretRepeatedByTheClient_IsNotInTheFailureOrTheLog(bool atConnect, bool fromReference)
	{
		InvalidOperationException failure = new(REPEATED);
		FakeSqs sqs = atConnect ? new() { ConnectFailure = failure } : new() { SendFailure = failure };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = SqsStepsHost.Services(
			sqs, static options => options.AllowedDestinations.Add("*"), Settings(fromReference), log);

		StepFailureException thrown = await Assert.ThrowsAsync<StepFailureException>(() => provider.SendAsync(new SqsSendRequestV1(SqsStepsHost.NAME, "orders", "{}", "id-1"))).ConfigureAwait(true);

		Assert.Contains(SqsStepsHost.NAME, thrown.Message, StringComparison.Ordinal);
		AssertHoldsNoKey(thrown.ToString());
		Assert.NotEmpty(log.Text);
		AssertHoldsNoKey(log.Text);
	}

	[Theory]
	[InlineData(false)]
	[InlineData(true)]
	public async Task TestAsync_SecretRepeatedByTheClient_IsNotInTheResultOrTheLog(bool fromReference)
	{
		FakeSqs sqs = new() { ConnectFailure = new InvalidOperationException(REPEATED) };
		using RecordingLoggerFactory log = new();
		await using ServiceProvider provider = SqsStepsHost.Services(sqs, settings: Settings(fromReference), log: log);
		IConnectionTester tester = provider.GetServices<IConnectionTester>().Single(static candidate => candidate.Type == "sqs");
		ConnectionDefinition connection = await provider.GetRequiredService<IConnectionSource>()
			.GetAsync(SqsStepsHost.NAME, Token).ConfigureAwait(true)
			?? throw new InvalidOperationException("The host configures the connection.");

		ConnectionTestResult result = await tester.TestAsync(connection, Token).ConfigureAwait(true);

		Assert.False(result.Succeeded);
		Assert.NotEqual(ConnectionFailureReason.None, result.Reason);
		AssertHoldsNoKey(result.ToString());
		AssertHoldsNoKey(log.Text);
	}

	// What the service says in an answer is text too
	[Fact]
	public async Task SendV1Async_SecretRepeatedInTheAnswer_IsNotInTheResult()
	{
		FakeSqs sqs = new() { ServiceMessageId = REPEATED };
		await using ServiceProvider provider = SqsStepsHost.Services(sqs, static options => options.AllowedDestinations.Add("*"));

		SqsSendResultV1 result = await provider.SendAsync(new SqsSendRequestV1(SqsStepsHost.NAME, "orders", "{}", "id-1")).ConfigureAwait(true);

		AssertHoldsNoKey(result.ServiceMessageId);
	}

	private static void AssertHoldsNoKey(string text)
	{
		Assert.DoesNotContain(SqsStepsHost.ACCESS_KEY, text, StringComparison.Ordinal);
		Assert.DoesNotContain(SqsStepsHost.SECRET_KEY, text, StringComparison.Ordinal);
	}

	private static Dictionary<string, string?> Settings(bool fromReference)
	{
		if (!fromReference)
		{
			return SqsStepsHost.Connection();
		}

		Dictionary<string, string?> settings = SqsStepsHost.Connection("secret:config:Secrets:Sqs");
		settings["Secrets:Sqs"] = SqsStepsHost.SECRET_KEY;
		return settings;
	}
}
