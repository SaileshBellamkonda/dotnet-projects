// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Governance.AuditChain;

/// <summary>
/// The events, the chains and the readings of a destination that the tests of the audit chain share.
/// </summary>
internal static class ChainFixtures
{
	/// <summary>The hash that the first record of a chain follows, written out in full so that no test reads it from the code under test: 64 zeros.</summary>
	internal const string GENESIS = "0000000000000000000000000000000000000000000000000000000000000000";

	/// <summary>An event with every member set to a value of its own, which the tests change one member at a time.</summary>
	internal static readonly AuditEvent Baseline = new()
	{
		Timestamp = new DateTimeOffset(2026, 3, 14, 15, 9, 26, TimeSpan.Zero).AddTicks(1234567),
		Kind = DeviceOperationKind.SendCommand,
		Host = "router-1.example.net",
		Port = 22,
		DeviceType = "cisco_ios",
		Identity = "router-1.example.net:22",
		CredentialDomain = "lab",
		TransportName = "ssh",
		CommandCount = 3,
		IsDryRun = false,
		Outcome = AuditOutcome.Succeeded,
		FailureKind = null,
		Sequence = 42,
		Actor = "alice",
		ReasonCode = null,
		Duration = TimeSpan.FromTicks(15_000_000),
	};

	/// <summary>
	/// Waits until a counter of the code under test has reached the value a test needs, for a call that runs on another thread and gives no other sign that it got there. The condition is read once a millisecond, and the wait fails after 30 seconds.
	/// </summary>
	/// <param name="condition">A condition that stays true once it holds.</param>
	/// <returns>A task that completes when the condition holds.</returns>
	internal static async Task UntilAsync(Func<bool> condition)
	{
		long start = Stopwatch.GetTimestamp();
		while (!condition())
		{
			Assert.True(Stopwatch.GetElapsedTime(start) < TimeSpan.FromSeconds(30), "The condition did not become true.");
			await Task.Delay(TimeSpan.FromMilliseconds(1), TestContext.Current.CancellationToken);
		}
	}

	/// <summary>Gets the lines of a destination: its text split at the line feeds, without the empty text after the last one.</summary>
	/// <param name="destination">The destination.</param>
	/// <returns>The lines.</returns>
	internal static string[] Lines(MemoryStream destination) => Text(destination).Split('\n', StringSplitOptions.RemoveEmptyEntries);

	/// <summary>Gets the whole text of a destination.</summary>
	/// <param name="destination">The destination.</param>
	/// <returns>The text.</returns>
	internal static string Text(MemoryStream destination) => Encoding.UTF8.GetString(destination.ToArray());

	/// <summary>Writes events to a new sink over a new destination and returns the lines the destination holds.</summary>
	/// <param name="events">The events, in the order they are written.</param>
	/// <returns>The lines of the chain that the events made.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The sink owns the destination and disposes it; the lines are read from the memory that stays.")]
	internal static async Task<string[]> ChainOfAsync(params IReadOnlyList<AuditEvent> events)
	{
		ScriptedStream destination = new();
		await using HashChainedAuditSink sink = new(() => destination, AuditChainHead.Genesis, maxPendingRecords: 1024);
		foreach (AuditEvent auditEvent in events)
		{
			await sink.WriteAsync(auditEvent, TestContext.Current.CancellationToken);
		}

		return Lines(destination);
	}

	/// <summary>Makes five events that differ in every member the tests look at.</summary>
	/// <returns>The events.</returns>
	internal static AuditEvent[] FiveEvents() =>
	[
		Baseline with { Sequence = 7, Host = "alpha.example.net", Port = 22 },
		Baseline with { Sequence = 3, Host = "bravo.example.net", Port = 23, Outcome = AuditOutcome.Failed, FailureKind = NetTillerFailureKind.ReadTimeout },
		Baseline with { Sequence = 9, Host = "charlie.example.net", Port = 24, IsDryRun = true },
		Baseline with { Sequence = 12, Host = "delta.example.net", Port = 25, Outcome = AuditOutcome.Denied, ReasonCode = "policy.blocked" },
		Baseline with { Sequence = 99, Host = "echo.example.net", Port = 26, CredentialDomain = null, TransportName = null, Actor = null },
	];

	/// <summary>Reads the hash and the index of a record line, by looking for the members by name, so that a test does not need the verifier to read one.</summary>
	/// <param name="line">The line.</param>
	/// <param name="member">The name of the member.</param>
	/// <returns>The text of the value of the member, without quotes.</returns>
	internal static string ValueOf(string line, string member)
	{
		using JsonDocument document = JsonDocument.Parse(line);
		JsonElement value = document.RootElement.GetProperty(member);
		return value.ValueKind == JsonValueKind.String ? value.GetString()! : value.GetRawText();
	}
}
