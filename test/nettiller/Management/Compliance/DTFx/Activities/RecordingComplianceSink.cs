// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Management.Compliance.DTFx.Activities;

/// <summary>
/// A scan sink that keeps what the activities published to it.
/// </summary>
[SuppressMessage("Performance", "CA1812:Avoid uninstantiated internal classes", Justification = "The container creates it.")]
internal sealed class RecordingComplianceSink : IComplianceScanSink
{
	private readonly Lock _gate = new();

	private readonly List<(ComplianceDeviceReport? Report, ConfigDrift? Drift, string Key)> _published = [];

	/// <summary>Gets what was published, in order.</summary>
	public IReadOnlyList<(ComplianceDeviceReport? Report, ConfigDrift? Drift, string Key)> Published
	{
		get
		{
			lock (_gate)
			{
				return [.. _published];
			}
		}
	}

	/// <summary>Gets or sets a value indicating whether the next publish fails, and only that one.</summary>
	public bool FailNext { get; set; }

	/// <inheritdoc/>
	public Task PublishAsync(ComplianceDeviceReport? deviceReport, ConfigDrift? drift, string idempotencyKey, CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			if (FailNext)
			{
				FailNext = false;
				return Task.FromException(new IOException("The sink is not reachable."));
			}

			_published.Add((deviceReport, drift, idempotencyKey));
		}

		return Task.CompletedTask;
	}
}
