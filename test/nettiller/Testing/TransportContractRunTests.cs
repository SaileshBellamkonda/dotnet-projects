// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// Runs scenarios of the transport contract against the replay transport behind a harness that misdescribes it or whose sessions fail to close, so that the package itself shows that a scenario names the harness that
/// declares more than its transport does, and that a failing teardown does not replace the verdict of a scenario that passed.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TransportContractRunTests
{
	/// <summary>
	/// Verifies that a harness that declares its transport abortable, while the transport does not implement the abort, fails an abort scenario with that statement.
	/// </summary>
	[Fact]
	public async Task AbortScenario_OnAHarnessThatDeclaresAnAbortTheTransportLacks_FailsWithThatStatement()
	{
		// Arrange
		await using DecoratedHarness harness = new(isAbortable: true, throwingTeardown: false);

		// Act
		ContractViolationException violation = await Assert.ThrowsAsync<ContractViolationException>(() => Run(harness, "Abort_ReturnsAtOnce_AndMarksTheTransportClosed"));

		// Assert
		Assert.Contains("The harness declares IsAbortable = True, but the transport does not implement IAbortableTransport", violation.Message, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a session whose teardown throws does not replace the verdict of a scenario that passed.
	/// </summary>
	/// <param name="name">The name of the scenario.</param>
	/// <returns>A task that completes when the scenario has run.</returns>
	[Theory]
	[InlineData("IsAlive_AfterOpen_IsTrue")]
	[InlineData("Write_Text_ArrivesVerbatim")]
	public async Task Scenario_OnASessionWhoseTeardownThrows_KeepsTheVerdictOfTheScenario(string name)
	{
		// Arrange
		await using DecoratedHarness harness = new(isAbortable: false, throwingTeardown: true);

		// Act
		Exception? failure = await Record.ExceptionAsync(() => Run(harness, name));

		// Assert
		Assert.Null(failure);
	}

	private static Task Run(DecoratedHarness harness, string name) => TransportContractScenarios.Find(name).RunAsync(harness, TestContext.Current.CancellationToken);

	// The replay harness with the abort declared as the test says, and with sessions whose teardown can be made to throw.
	private sealed class DecoratedHarness(bool isAbortable, bool throwingTeardown) : ITransportContractHarness
	{
		private readonly ReplayTransportContractHarness _inner = new();

		public TransportContractCapabilities Capabilities { get; } = new()
		{
			WaitsInRealTime = false,
			SupportsBinaryInput = false,
			IsAbortable = isAbortable,
			SupportsStalledPeer = false,
			SupportsConcurrentUse = false,
		};

		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The decorated session owns the inner one and disposes it.")]
		public async ValueTask<ITransportContractSession> OpenAsync(TransportContractOptions options, CancellationToken cancellationToken)
		{
			ITransportContractSession session = await _inner.OpenAsync(options, cancellationToken);
			return new DecoratedSession(session, throwingTeardown);
		}

		public ValueTask DisposeAsync() => _inner.DisposeAsync();
	}

	private sealed class DecoratedSession(ITransportContractSession inner, bool throwingTeardown) : ITransportContractSession
	{
		public IDeviceTransport Transport => inner.Transport;

		public ITransportContractPeer Peer => inner.Peer;

		public TimeProvider TimeProvider => inner.TimeProvider;

		public async ValueTask DisposeAsync()
		{
			await inner.DisposeAsync();
			if (throwingTeardown)
			{
				throw new InvalidOperationException("The teardown failed.");
			}
		}
	}
}
