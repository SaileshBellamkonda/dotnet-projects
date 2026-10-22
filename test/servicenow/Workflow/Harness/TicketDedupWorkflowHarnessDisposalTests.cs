// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.ServiceNow.Workflow.Harness;

/// <summary>
/// Verifies that <see cref="TicketDedupWorkflowHarness"/> disposes the service provider it built.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TicketDedupWorkflowHarnessDisposalTests
{
	#region Disposal

	/// <summary>
	/// Verifies that disposing the harness disposes the services its provider created.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_DisposesTheServicesTheProviderCreated()
	{
		// Arrange
		DisposalRecordingSerializer? created = null;
		HarnessOptions options = new()
		{
			// The harness resolves the serializer when it is built, so the provider creates this one and owns it.
			ConfigureServices = services => services.AddSingleton<IPayloadSerializer>(_ => created = new DisposalRecordingSerializer()),
		};
		TicketDedupWorkflowHarness harness = TicketDedupWorkflowHarness.Start(options);
		Assert.NotNull(created);
		Assert.False(created.IsDisposed);

		// Act
		await harness.DisposeAsync();

		// Assert
		Assert.True(created.IsDisposed);
	}

	#endregion

	private sealed class DisposalRecordingSerializer : IPayloadSerializer, IDisposable
	{
		public bool IsDisposed { get; private set; }

		public string? Serialize(object? value) => JsonPayloadSerializer.Default.Serialize(value);

		public string? Serialize(object? value, bool formatted) => JsonPayloadSerializer.Default.Serialize(value, formatted);

		public object? Deserialize(string? data, Type type) => JsonPayloadSerializer.Default.Deserialize(data, type);

		public void Dispose() => IsDisposed = true;
	}
}
