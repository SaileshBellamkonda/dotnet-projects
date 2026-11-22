// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Claims;

using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.SignalR;

namespace GoldBull.Apps.Workflow.Server;

/// <summary>
/// Verifies the gate that holds the start of circuits.
/// </summary>
[SuppressMessage("Maintainability", "CA1515:Consider making public types internal", Justification = "xUnit test class; must be public for test discovery.")]
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class CircuitStartGateTests
{
	/// <summary>
	/// Verifies that a circuit which starts after the gate was disposed, as a late one of a host that is stopping does, is let through.
	/// </summary>
	[Fact]
	public async Task ACircuitThatStartsAfterDisposal_IsLetThrough()
	{
		// Arrange
		using CircuitStartGate gate = new();
		await using ServiceProvider services = new ServiceCollection().BuildServiceProvider();
		using CircuitHub hub = new();
		HubInvocationContext start = new(new CallerContext(), services, hub, typeof(CircuitHub).GetMethod(nameof(CircuitHub.StartCircuit))!, []);
		gate.Dispose();

		// Act
		object? result = await gate.InvokeMethodAsync(start, static _ => ValueTask.FromResult<object?>("started"));

		// Assert
		Assert.Equal("started", result);
	}

	private sealed class CircuitHub : Hub
	{
		[SuppressMessage("Performance", "CA1822:Mark members as static", Justification = "A hub method is an instance method.")]
		public void StartCircuit()
		{
		}
	}

	private sealed class CallerContext : HubCallerContext
	{
		public override string ConnectionId => "connection";

		public override string? UserIdentifier => null;

		public override ClaimsPrincipal? User => null;

		public override IDictionary<object, object?> Items { get; } = new Dictionary<object, object?>();

		public override IFeatureCollection Features { get; } = new FeatureCollection();

		public override CancellationToken ConnectionAborted => CancellationToken.None;

		public override void Abort()
		{
		}
	}
}
