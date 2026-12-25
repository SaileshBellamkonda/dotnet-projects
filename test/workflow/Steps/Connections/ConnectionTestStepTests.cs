// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Workflow.Steps.Connections;

/// <summary>Tests the step <c>Connections/Test</c>.</summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
[SuppressMessage("Reliability", "CA2007:Consider calling ConfigureAwait on the awaited task", Justification = "A test has no context to leave.")]
public sealed class ConnectionTestStepTests
{
	public static TheoryData<ConnectionFailureReason> Outcomes => new(Enum.GetValues<ConnectionFailureReason>());

	[Theory]
	[MemberData(nameof(Outcomes))]
	public async Task TheStep_ReturnsWhatTheTesterOfTheTypeFound(ConnectionFailureReason reason)
	{
		await using ConnectionStepsHost host = new();
		host.Tester.Reason = reason;

		ConnectionTestResult result = await host.Steps.TestV1Async("crm", TestContext.Current.CancellationToken);

		Assert.Equal(reason, result.Reason);
		Assert.Equal(reason == ConnectionFailureReason.None, result.Succeeded);
		Assert.Equal(2, result.StatusClass);
		Assert.Equal(["crm"], host.Tester.Tested);
	}

	// A connection that lists the step, and a type written in another case.
	[Fact]
	public async Task AConnectionThatAdmitsTheStep_IsTested()
	{
		await using ConnectionStepsHost host = new();

		ConnectionTestResult result = await host.Steps.TestV1Async("admitted", TestContext.Current.CancellationToken);

		Assert.True(result.Succeeded);
	}

	[Fact]
	public async Task ATesterThatThrowsAConnectionException_GivesItsReasonAndStatusClass()
	{
		await using ConnectionStepsHost host = new();
		host.Tester.Failure = new ConnectionException("crm", ConnectionFailureReason.SecretUnavailable) { StatusCode = 503 };

		ConnectionTestResult result = await host.Steps.TestV1Async("crm", TestContext.Current.CancellationToken);

		Assert.False(result.Succeeded);
		Assert.Equal(5, result.StatusClass);
		Assert.Equal(ConnectionFailureReason.SecretUnavailable, result.Reason);
		Assert.Equal(["crm"], host.Tester.Tested);
	}

	// A failed step keeps its message in the history, and what a tester throws may quote the service or a secret.
	[Fact]
	public async Task ATesterThatThrowsAnythingElse_FailsTheStep_WithoutWhatItSaid()
	{
		await using ConnectionStepsHost host = new();
		host.Tester.Failure = new InvalidDataException($"The service echoed {ConnectionStepsHost.SECRET}.");

		InvalidOperationException thrown = await Assert.ThrowsAsync<InvalidOperationException>(
			() => host.Steps.TestV1Async("crm", TestContext.Current.CancellationToken));

		Assert.Null(thrown.InnerException);
		Assert.Contains("crm", thrown.Message, StringComparison.Ordinal);
		Assert.Contains(nameof(InvalidDataException), thrown.Message, StringComparison.Ordinal);
		Assert.DoesNotContain(ConnectionStepsHost.SECRET, thrown.ToString(), StringComparison.Ordinal);
	}

	// The step answers with a reason instead of failing, and no tester sees the connection.
	[Theory]
	[InlineData("nothing", ConnectionFailureReason.UnknownConnection)]
	[InlineData("limited", ConnectionFailureReason.StepNotAllowed)]
	[InlineData("mail", ConnectionFailureReason.NoTester)]
	public async Task AConnectionThatCannotBeTested_GivesTheReason(string name, ConnectionFailureReason reason)
	{
		await using ConnectionStepsHost host = new();

		ConnectionTestResult result = await host.Steps.TestV1Async(name, TestContext.Current.CancellationToken);

		Assert.False(result.Succeeded);
		Assert.Null(result.StatusClass);
		Assert.Equal(reason, result.Reason);
		Assert.Empty(host.Tester.Tested);
	}
}
